using System.Text.Json.Serialization;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Billing.Data;
using Boilerplate.Modules.Billing.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace Boilerplate.Modules.Billing.Features;

internal sealed class StripeEvents(
    BillingDbContext db,
    SubscriptionSync sync,
    IStripeGateway stripe,
    IUserDirectory users,
    IEnumerable<IPaymentListener> listeners,
    TimeProvider clock,
    ILogger<StripeEvents> logger)
{
    /// <summary>Returns false for a delivery that was already handled or is being handled.</summary>
    public async Task<bool> ProcessAsync(Event received, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO billing.stripe_webhook_events (event_id, event_type, status, attempts, updated_at)
             VALUES ({received.Id}, {received.Type}, 'received', 0, {now}) ON CONFLICT DO NOTHING
             """, ct);

        // A claim older than five minutes belongs to a process that died.
        var abandoned = now.AddMinutes(-5);
        var events = db.WebhookEvents.Where(e => e.EventId == received.Id);
        var claimed = await events
            .Where(e => e.Status != "processed" && (e.Status != "processing" || e.UpdatedAt < abandoned))
            .ExecuteUpdateAsync(set => set
                .SetProperty(e => e.Status, "processing")
                .SetProperty(e => e.Attempts, e => e.Attempts + 1)
                .SetProperty(e => e.UpdatedAt, now), ct);
        if (claimed == 0)
        {
            return false;
        }

        try
        {
            await DispatchAsync(received, ct);
            await events.ExecuteUpdateAsync(set => set
                .SetProperty(e => e.Status, "processed")
                .SetProperty(e => e.LastError, (string?)null), ct);
            return true;
        }
        catch (Exception exception)
        {
            var message = exception.Message[..Math.Min(exception.Message.Length, 1000)];
            await events.ExecuteUpdateAsync(set => set
                .SetProperty(e => e.Status, "failed")
                .SetProperty(e => e.LastError, message), CancellationToken.None);
            throw;
        }
    }

    public async Task<string?> CompleteCheckoutAsync(Session session, CancellationToken ct)
    {
        if (!int.TryParse(session.Metadata?.GetValueOrDefault("organization_id"), out var organizationId)
            || session.SubscriptionId is null)
        {
            return null;
        }

        var remote = await stripe.GetSubscriptionAsync(session.SubscriptionId, ct);
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.OrganizationId == organizationId, ct);
        if (row is null)
        {
            row = new Domain.Subscription { OrganizationId = organizationId };
            db.Subscriptions.Add(row);
        }

        row.StripeCustomerId = session.CustomerId ?? row.StripeCustomerId;
        return await sync.ApplyAsync(row, remote, ct);
    }

    private Task DispatchAsync(Event received, CancellationToken ct) => (received.Type, received.Data.Object) switch
    {
        ("checkout.session.completed", Session { Mode: "subscription" } session) => CompleteCheckoutAsync(session, ct),
        ("customer.subscription.created" or "customer.subscription.updated", Stripe.Subscription s) =>
            UpdateAsync(s, received.Created, deleted: false, ct),
        ("customer.subscription.deleted", Stripe.Subscription s) => UpdateAsync(s, received.Created, deleted: true, ct),
        ("invoice.paid" or "invoice.payment_succeeded", Invoice invoice) => InvoiceAsync(invoice, paid: true, ct),
        ("invoice.payment_failed", Invoice invoice) => InvoiceAsync(invoice, paid: false, ct),
        ("charge.refunded", Charge charge) => MarkAsync(charge.PaymentIntentId, "refunded", ct),
        ("charge.dispute.created" or "charge.dispute.funds_withdrawn", Dispute dispute) =>
            MarkAsync(dispute.PaymentIntentId, "disputed", ct),
        _ => Task.CompletedTask,
    };

    private async Task<Domain.Subscription?> FindAsync(string? subscriptionId, string? customerId, CancellationToken ct) =>
        await db.Subscriptions.FirstOrDefaultAsync(
            s => subscriptionId != null && s.StripeSubscriptionId == subscriptionId, ct)
        ?? await db.Subscriptions.FirstOrDefaultAsync(
            s => customerId != null && s.StripeCustomerId == customerId, ct);

    private async Task UpdateAsync(Stripe.Subscription remote, DateTime created, bool deleted, CancellationToken ct)
    {
        var row = await FindAsync(remote.Id, remote.CustomerId, ct);
        var at = SubscriptionSync.Utc(created);
        // Ignore late deliveries, and events about an old subscription once a newer one is live.
        if (row is null || at < row.LastStripeEventAt
            || (row.StripeSubscriptionId is not null && row.StripeSubscriptionId != remote.Id && row.IsLive))
        {
            return;
        }

        row.LastStripeEventAt = at;
        if (!deleted)
        {
            await sync.ApplyAsync(row, remote, ct);
            return;
        }

        row.Status = "canceled";
        row.CanceledAt = clock.GetUtcNow();
        row.CancelAtPeriodEnd = false;
        SubscriptionSync.ClearSchedule(row);
        await db.SaveChangesAsync(ct);
        await sync.ApplyToOrganizationAsync(row, ct);
    }

    private async Task InvoiceAsync(Invoice invoice, bool paid, CancellationToken ct)
    {
        var subscriptionId = invoice.Parent?.SubscriptionDetails?.SubscriptionId;
        var row = await FindAsync(subscriptionId, invoice.CustomerId, ct);
        if (row is null)
        {
            // Can arrive before checkout.session.completed; failing makes Stripe retry.
            throw new InvalidOperationException($"No subscription for invoice {invoice.Id} yet");
        }

        var record = await db.History.FirstOrDefaultAsync(r => r.StripeInvoiceId == invoice.Id, ct);
        if (record is null)
        {
            record = new BillingRecord
            {
                SubscriptionId = row.Id,
                StripeInvoiceId = invoice.Id,
                Status = "pending",
                InvoiceDate = SubscriptionSync.Utc(invoice.Created) ?? clock.GetUtcNow(),
            };
            db.History.Add(record);
        }

        // A late failure event must not undo a payment or a refund.
        if (paid ? record.Status is "pending" or "failed" : record.Status == "pending")
        {
            record.Status = paid ? "paid" : "failed";
        }

        record.Amount = paid ? invoice.AmountPaid : invoice.AmountDue;
        record.Currency = invoice.Currency ?? "usd";
        record.PaidAt = paid ? SubscriptionSync.Utc(invoice.StatusTransitions?.PaidAt) ?? clock.GetUtcNow() : record.PaidAt;
        record.InvoiceUrl = invoice.HostedInvoiceUrl;
        record.InvoicePdf = invoice.InvoicePdf;
        record.Description = invoice.Description
            ?? (paid ? "Invoice for subscription" : "Failed payment for subscription");

        var changed = paid ? row.Status is "past_due" or "unpaid" or "incomplete" : row.Status is "active" or "trialing";
        if (changed)
        {
            row.Status = paid ? "active" : "past_due";
        }

        await db.SaveChangesAsync(ct);
        if (changed)
        {
            await sync.ApplyToOrganizationAsync(row, ct);
        }

        if (paid && invoice.AmountPaid > 0)
        {
            await NotifyAsync(row, invoice, ct);
        }
    }

    private async Task NotifyAsync(Domain.Subscription row, Invoice invoice, CancellationToken ct)
    {
        var active = listeners.Where(l => l.Enabled).ToList();
        if (active.Count == 0 || row.BillingUserId is not { } userId)
        {
            return;
        }

        var email = row.BillingEmail
            ?? (await users.GetAsync([userId], ct)).GetValueOrDefault(userId)?.Email;
        if (email is null)
        {
            logger.LogWarning("No billing email for user {UserId}; invoice {Invoice} not forwarded", userId, invoice.Id);
            return;
        }

        var plan = await db.Plans.AsNoTracking().Where(p => p.Id == row.PlanId).Select(p => p.DisplayName)
            .FirstOrDefaultAsync(ct) ?? "Subscription";
        var currency = (invoice.Currency ?? "usd").ToUpperInvariant();
        var zeroDecimal = currency is "JPY" or "KRW" or "CLP" or "VND";
        var settled = await stripe.GetSettledBrlAsync(invoice.Id, ct);
        var paidInvoice = new PaidInvoice(userId, email, invoice.Id, row.StripeSubscriptionId,
            zeroDecimal ? invoice.AmountPaid : invoice.AmountPaid / 100m, currency, plan, settled);
        foreach (var listener in active)
        {
            await listener.OnInvoicePaidAsync(paidInvoice, ct);
        }
    }

    private async Task MarkAsync(string? paymentIntentId, string status, CancellationToken ct)
    {
        if (paymentIntentId is null || await stripe.FindInvoiceIdAsync(paymentIntentId, ct) is not { } invoiceId)
        {
            return;
        }

        var record = await db.History.FirstOrDefaultAsync(r => r.StripeInvoiceId == invoiceId, ct);
        if (record is not null)
        {
            record.Status = status;
            await db.SaveChangesAsync(ct);
        }
    }
}

/// <summary>Carries "status" for a processed delivery and "duplicate" for a repeated one.</summary>
public sealed record StripeWebhookReceipt(
    bool Received,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Duplicate = null);

public static class StripeWebhook
{
    public static void MapStripeWebhook(this IEndpointRouteBuilder routes) =>
        routes.MapPost("/webhooks/stripe", HandleAsync).WithTags("webhooks");

    private static async Task<Ok<StripeWebhookReceipt>> HandleAsync(
        HttpRequest request, IOptions<StripeOptions> options, IServiceProvider services, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.WebhookSecret))
        {
            throw ApiException.Unavailable("Stripe webhook is not configured");
        }

        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync(ct);
        Event received;
        try
        {
            received = EventUtility.ConstructEvent(
                body, request.Headers["Stripe-Signature"], options.Value.WebhookSecret,
                throwOnApiVersionMismatch: false);
        }
        catch (StripeException)
        {
            throw ApiException.BadRequest("WEBHOOK_INVALID_SIGNATURE", "Invalid signature");
        }

        var events = (StripeEvents)services.GetService(typeof(StripeEvents))!;
        return await events.ProcessAsync(received, ct)
            ? TypedResults.Ok(new StripeWebhookReceipt(true, Status: "success"))
            : TypedResults.Ok(new StripeWebhookReceipt(true, Duplicate: true));
    }
}
