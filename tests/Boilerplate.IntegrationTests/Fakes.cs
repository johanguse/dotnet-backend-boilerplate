using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Email;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Billing.Features;
using Stripe.Checkout;

namespace Boilerplate.IntegrationTests;

public sealed class FakeStorage : IFileStorage
{
    public ConcurrentDictionary<string, string> Files { get; } = new();

    public Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        Files[key] = contentType;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        Files.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<string> DownloadUrlAsync(string key, TimeSpan lifetime) => Task.FromResult($"https://signed/{key}");

    public Task<string> UploadUrlAsync(string key, string contentType, TimeSpan lifetime) =>
        Task.FromResult($"https://signed-put/{key}");

    public string PublicUrl(string key) => $"https://files.test/{key}";

    public string? KeyFromUrl(string url) =>
        url.StartsWith("https://files.test/", StringComparison.Ordinal) ? url["https://files.test/".Length..] : null;
}

public sealed class FakeEmail : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();

    public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        Sent.Enqueue(message);
        return Task.FromResult(true);
    }

    public string TokenFor(string address) =>
        Sent.Last(m => m.To == address).Text.Split("token=")[1];
}

/// <summary>Holds subscriptions the way Stripe would, so webhooks and plan changes can be driven.</summary>
public sealed class FakeStripe : IStripeGateway
{
    public ConcurrentDictionary<string, Stripe.Subscription> Subscriptions { get; } = new();
    public ConcurrentDictionary<string, Session> Sessions { get; } = new();
    public ConcurrentDictionary<string, string> Scheduled { get; } = new();
    public ConcurrentQueue<(string Customer, BillingProfile Profile)> Profiles { get; } = new();

    public static Stripe.Subscription Subscription(
        string id, string customer, string price, long amount, string status = "active") => new()
        {
            Id = id,
            CustomerId = customer,
            Status = status,
            Items = new Stripe.StripeList<Stripe.SubscriptionItem>
            {
                Data =
            [
                new Stripe.SubscriptionItem
                {
                    Id = $"si_{id}",
                    Price = new Stripe.Price
                    {
                        Id = price,
                        UnitAmount = amount,
                        Recurring = new Stripe.PriceRecurring { Interval = "month" },
                    },
                    CurrentPeriodStart = DateTime.UtcNow,
                    CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1),
                },
            ],
            },
        };

    public Task<string> CreateCustomerAsync(string email, string name, int organizationId, CancellationToken ct) =>
        Task.FromResult($"cus_{organizationId}");

    public Task UpdateCustomerAsync(string customerId, BillingProfile profile, CancellationToken ct)
    {
        Profiles.Enqueue((customerId, profile));
        return Task.CompletedTask;
    }

    public Task<Session> CreateCheckoutAsync(CheckoutSpec spec, CancellationToken ct)
    {
        var session = new Session
        {
            Id = $"cs_{spec.CustomerId}",
            Url = "https://checkout.test/pay",
            Mode = "subscription",
            Status = "complete",
            CustomerId = spec.CustomerId,
            SubscriptionId = $"sub_{spec.CustomerId}",
            Metadata = spec.Metadata,
            SuccessUrl = spec.SuccessUrl,
            CancelUrl = spec.CancelUrl,
        };
        Sessions[session.Id] = session;
        var amount = spec.PriceId.Contains("business", StringComparison.Ordinal) ? 4900 : 1900;
        Subscriptions[session.SubscriptionId] =
            Subscription(session.SubscriptionId, spec.CustomerId, spec.PriceId, amount);
        return Task.FromResult(session);
    }

    public Task<Session> GetCheckoutAsync(string sessionId, CancellationToken ct) => Task.FromResult(Sessions[sessionId]);

    public Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct) =>
        Task.FromResult($"https://portal.test/?return={returnUrl}");

    public Task<Stripe.Subscription> GetSubscriptionAsync(string subscriptionId, CancellationToken ct) =>
        Task.FromResult(Subscriptions[subscriptionId]);

    public Task<long?> PreviewChangeAsync(
        string customerId, string subscriptionId, string itemId, string priceId, CancellationToken ct) =>
        Task.FromResult<long?>(3000);

    public Task<Stripe.Subscription> ChangePriceAsync(
        string subscriptionId, string itemId, string priceId, CancellationToken ct)
    {
        var current = Subscriptions[subscriptionId];
        return Task.FromResult(Subscriptions[subscriptionId] =
            Subscription(subscriptionId, current.CustomerId, priceId, 4900));
    }

    public Task SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct)
    {
        Subscriptions[subscriptionId].CancelAtPeriodEnd = cancel;
        return Task.CompletedTask;
    }

    public Task SchedulePriceChangeAsync(string subscriptionId, string priceId, CancellationToken ct)
    {
        Scheduled[subscriptionId] = priceId;
        return Task.CompletedTask;
    }

    public Task ReleaseScheduleAsync(string subscriptionId, CancellationToken ct)
    {
        Scheduled.TryRemove(subscriptionId, out _);
        return Task.CompletedTask;
    }

    public Task<string?> FindInvoiceIdAsync(string paymentIntentId, CancellationToken ct) =>
        Task.FromResult<string?>(paymentIntentId.Replace("pi_", "in_", StringComparison.Ordinal));

    public Task<decimal?> GetSettledBrlAsync(string invoiceId, CancellationToken ct) => Task.FromResult<decimal?>(null);
}

/// <summary>Stands in for OpenRouter, IBGE, PTAX and Fiscal Nacional.</summary>
public sealed class FakeInternet : HttpMessageHandler
{
    public ConcurrentQueue<string> Requests { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Enqueue($"{url} {body}");
        var response = request.RequestUri.Host switch
        {
            "openrouter.ai" => "data: {\"choices\":[{\"delta\":{\"content\":\"Hel\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"lo\"}}]}\n\ndata: [DONE]\n\n",
            "servicodados.ibge.gov.br" => """[{"id":3550308,"nome":"São Paulo"}]""",
            "olinda.bcb.gov.br" => """{"value":[{"cotacaoVenda":5.0}]}""",
            _ => """{"referencia":"r","status":"processing"}""",
        };
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(response, Encoding.UTF8, "application/json"),
        };
    }
}
