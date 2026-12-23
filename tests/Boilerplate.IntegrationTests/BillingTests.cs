using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Boilerplate.IntegrationTests;

[Collection("api")]
public sealed class BillingTests(ApiFixture api) : TestBase(api)
{
    private async Task<(HttpClient Owner, int Org, string Base)> SubscribeAsync(string plan, string username = "alice")
    {
        var owner = await Api.ClientForAsync(username);
        var org = await CreateOrganizationAsync(owner);
        var url = $"{V1}/subscriptions/organizations/{org}";
        var session = await ReadAsync(await owner.PostAsJsonAsync($"{url}/checkout", new { plan }));
        await ReadAsync(await owner.PostAsJsonAsync($"{url}/verify-checkout",
            new { session_id = session.GetProperty("session_id").GetString() }));
        return (owner, org, url);
    }

    private async Task<int> MaxProjectsAsync(HttpClient client, int org) =>
        (await ReadAsync(await client.GetAsync($"{V1}/organizations/{org}"))).GetProperty("max_projects").GetInt32();

    [Fact]
    public async Task A_paid_plan_raises_the_limit_and_ending_it_restores_it()
    {
        var (owner, org, url) = await SubscribeAsync("pro");
        Assert.Equal(10, await MaxProjectsAsync(owner, org));

        var subscription = await ReadAsync(await owner.GetAsync($"{V1}/subscriptions/{org}"));
        Assert.Equal("active", subscription.GetProperty("status").GetString());
        Assert.Equal("pro", subscription.GetProperty("plan").GetProperty("name").GetString());
        var usage = await ReadAsync(await owner.GetAsync($"{url}/usage"));
        Assert.Equal(10, usage.GetProperty("max_projects").GetInt32());

        await ProblemAsync(await owner.PostAsJsonAsync($"{url}/checkout", new { plan = "business" }),
            HttpStatusCode.Conflict, "SUBSCRIPTION_ACTIVE");
        await ProblemAsync(await owner.DeleteAsync($"{V1}/organizations/{org}"),
            HttpStatusCode.Conflict, "SUBSCRIPTION_ACTIVE");

        await ReadAsync(await StripeEventAsync("customer.subscription.deleted",
            new { id = $"sub_cus_{org}", @object = "subscription", customer = $"cus_{org}", status = "canceled" }));
        Assert.Equal(3, await MaxProjectsAsync(owner, org));
    }

    [Fact]
    public async Task Plan_changes_upgrade_now_and_schedule_downgrades()
    {
        var (owner, org, url) = await SubscribeAsync("pro");

        var preview = await ReadAsync(await owner.PostAsJsonAsync($"{url}/change-plan/preview", new { plan = "business" }));
        Assert.Equal("upgrade", preview.GetProperty("change").GetString());
        var changed = await ReadAsync(await owner.PostAsJsonAsync($"{url}/change-plan", new { plan = "business" }));
        Assert.Equal("changed", changed.GetProperty("result").GetString());
        Assert.Equal(50, await MaxProjectsAsync(owner, org));

        var scheduled = await ReadAsync(await owner.PostAsJsonAsync($"{url}/change-plan", new { plan = "pro" }));
        Assert.Equal("scheduled", scheduled.GetProperty("result").GetString());
        Assert.Equal("price_pro_monthly", Api.Stripe.Scheduled[$"sub_cus_{org}"]);
        Assert.Equal(50, await MaxProjectsAsync(owner, org));

        await ReadAsync(await owner.PostAsync($"{url}/cancel", null));
        Assert.False(Api.Stripe.Scheduled.ContainsKey($"sub_cus_{org}"));
        var same = await ReadAsync(await owner.PostAsJsonAsync($"{url}/change-plan", new { plan = "business" }));
        Assert.Equal("same", same.GetProperty("result").GetString());
        Assert.False(Api.Stripe.Subscriptions[$"sub_cus_{org}"].CancelAtPeriodEnd);
    }

    [Fact]
    public async Task Invoices_are_recorded_once_and_issue_one_tax_document_each()
    {
        var (owner, org, url) = await SubscribeAsync("pro", "bob");
        await ReadAsync(await owner.PostAsJsonAsync($"{V1}/fiscal/tax-info", new
        {
            country = "br",
            isBrazilian = true,
            fullName = "Bob",
            cpfCnpj = "12345678901",
            address = "Rua A",
            cityCode = "3550308",
            postalCode = "01000-000",
        }), HttpStatusCode.Created);

        object Invoice(string id) => new
        {
            id,
            @object = "invoice",
            customer = $"cus_{org}",
            amount_paid = 1900,
            amount_due = 1900,
            currency = "usd",
            created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            parent = new { type = "subscription_details", subscription_details = new { subscription = $"sub_cus_{org}" } },
        };

        var first = $"in_{org}_1";
        await ReadAsync(await StripeEventAsync("invoice.paid", Invoice(first), $"evt_{first}"));
        var repeat = await ReadAsync(await StripeEventAsync("invoice.paid", Invoice(first), $"evt_{first}"));
        Assert.True(repeat.GetProperty("duplicate").GetBoolean());
        await ReadAsync(await StripeEventAsync("invoice.payment_succeeded", Invoice(first)));
        await ReadAsync(await StripeEventAsync("invoice.paid", Invoice($"in_{org}_2")));

        var documents = (await ReadAsync(await owner.GetAsync($"{V1}/fiscal/nfse"))).GetProperty("items")
            .EnumerateArray().Where(n => n.GetProperty("stripeInvoiceId").GetString()!.StartsWith($"in_{org}_", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, documents.Count);
        Assert.Equal(95m, documents[0].GetProperty("valueBrl").GetDecimal());

        await ReadAsync(await StripeEventAsync("charge.refunded",
            new { id = "ch_1", @object = "charge", payment_intent = $"pi_{org}_1" }));
        var history = (await ReadAsync(await owner.GetAsync($"{url}/billing-history"))).GetProperty("items")
            .EnumerateArray().ToDictionary(
                h => h.GetProperty("stripe_invoice_id").GetString()!, h => h.GetProperty("status").GetString());
        Assert.Equal("refunded", history[first]);
        Assert.Equal("paid", history[$"in_{org}_2"]);

        await ReadAsync(await StripeEventAsync("invoice.payment_failed", Invoice($"in_{org}_3")));
        var failed = await ReadAsync(await owner.GetAsync($"{url}/subscription"));
        Assert.Equal("past_due", failed.GetProperty("status").GetString());

        // Someone else's document looks missing.
        var alice = await Api.ClientForAsync("alice");
        var id = documents[0].GetProperty("id").GetInt32();
        await ReadAsync(await owner.GetAsync($"{V1}/fiscal/nfse/{id}"));
        await ProblemAsync(await alice.GetAsync($"{V1}/fiscal/nfse/{id}"), HttpStatusCode.NotFound, "NFSE_NOT_FOUND");

        var payload = JsonSerializer.Serialize(new
        {
            @event = "nfse.authorized",
            reference = documents[0].GetProperty("reference").GetString(),
            status = "authorized",
            nfse_number = "42",
            timestamp = "now",
        });
        var request = new HttpRequestMessage(HttpMethod.Post, $"{V1}/fiscal/webhook")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Fiscal-Signature", Hmac(ApiFixture.FiscalSecret, payload));
        await ReadAsync(await Api.CreateClient().SendAsync(request));
        var authorized = await ReadAsync(await owner.GetAsync($"{V1}/fiscal/nfse/{id}"));
        Assert.Equal("42", authorized.GetProperty("nfseNumber").GetString());
    }

    [Fact]
    public async Task Billing_is_for_admins_and_redirects_stay_on_the_frontend()
    {
        var (owner, org, url) = await SubscribeAsync("pro");
        var member = await JoinAsync(owner, org, "bob", "member");
        await ReadAsync(await member.GetAsync($"{url}/subscription"));
        await ProblemAsync(await member.PostAsync($"{url}/portal", null),
            HttpStatusCode.Forbidden, "AUTH_INSUFFICIENT_PERMISSIONS");
        await ProblemAsync(await member.GetAsync($"{url}/billing-history"),
            HttpStatusCode.Forbidden, "AUTH_INSUFFICIENT_PERMISSIONS");
        var outsider = await Api.ClientForAsync("guest");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{url}/subscription")).StatusCode);

        var portal = await ReadAsync(await owner.PostAsync($"{url}/portal?return_url=https://evil.test/", null));
        Assert.DoesNotContain("evil", portal.GetProperty("portal_url").GetString(), StringComparison.Ordinal);

        var free = await CreateOrganizationAsync(owner);
        await ReadAsync(await owner.PostAsJsonAsync($"{V1}/subscriptions/checkout",
            new { organizationId = free, price_id = "price_pro_yearly", cycle = "yearly", return_to = "//evil.test", success_url = "https://evil.test/" }));
        Assert.StartsWith("http://localhost:3000/settings/billing", Api.Stripe.Sessions[$"cs_cus_{free}"].SuccessUrl, StringComparison.Ordinal);
        await ProblemAsync(await owner.PostAsJsonAsync($"{V1}/subscriptions/organizations/{await CreateOrganizationAsync(owner)}/checkout",
            new { price_id = "price_unknown" }), HttpStatusCode.ServiceUnavailable, "GENERAL_NOT_CONFIGURED");
    }

    [Fact]
    public async Task Billing_details_reach_only_the_users_own_customers()
    {
        var (_, theirs, _) = await SubscribeAsync("pro", "bob");
        var (alice, mine, _) = await SubscribeAsync("pro");

        await ReadAsync(await alice.PatchAsJsonAsync($"{V1}/users/me", new { companyName = "Alice Ltd" }));

        var updated = Api.Stripe.Profiles.Where(p => p.Profile.Name == "Alice Ltd").Select(p => p.Customer).ToList();
        Assert.Contains($"cus_{mine}", updated);
        Assert.DoesNotContain($"cus_{theirs}", updated);
    }

    [Fact]
    public async Task Forged_stripe_events_are_rejected()
    {
        await ProblemAsync(await StripeEventAsync("invoice.paid", new { id = "in_x", @object = "invoice" }, secret: "wrong"),
            HttpStatusCode.BadRequest, "WEBHOOK_INVALID_SIGNATURE");
    }

    [Fact]
    public async Task Fiscal_reference_data()
    {
        var client = Api.CreateClient();
        Assert.Equal(27, (await ReadAsync(await client.GetAsync($"{V1}/fiscal/brazilian-states"))).GetArrayLength());
        var cities = await ReadAsync(await client.GetAsync($"{V1}/fiscal/brazilian-cities/sp"));
        Assert.Equal("3550308", cities[0].GetProperty("id").GetString());
        await ProblemAsync(await client.GetAsync($"{V1}/fiscal/brazilian-cities/zz"), HttpStatusCode.NotFound, "STATE_NOT_FOUND");
        foreach (var (document, valid) in new[] { ("12345678901", true), ("12345678000199", true), ("11111111111", false), ("1", false) })
        {
            var result = await ReadAsync(await client.GetAsync($"{V1}/fiscal/validate-cpf-cnpj/{document}"));
            Assert.Equal(valid, result.GetProperty("valid").GetBoolean());
        }

        var request = new HttpRequestMessage(HttpMethod.Post, $"{V1}/fiscal/webhook") { Content = new StringContent("{}") };
        request.Headers.Add("X-Fiscal-Signature", "00");
        await ProblemAsync(await client.SendAsync(request), HttpStatusCode.Unauthorized, "WEBHOOK_INVALID_SIGNATURE");
        var guest = await Api.ClientForAsync("admin");
        await ProblemAsync(await guest.PostAsJsonAsync($"{V1}/fiscal/tax-info",
            new { country = "BR", isBrazilian = true, fullName = "X" }), HttpStatusCode.BadRequest, "TAX_INFO_INCOMPLETE");
    }
}
