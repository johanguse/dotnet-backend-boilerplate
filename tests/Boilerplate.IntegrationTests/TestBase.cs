using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Boilerplate.IntegrationTests;

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;

public abstract class TestBase(ApiFixture api)
{
    protected ApiFixture Api { get; } = api;

    protected const string V1 = "/api/v1";

    protected static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    protected static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await ReadAsync(response, status);
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    protected static async Task<int> CreateOrganizationAsync(HttpClient client) => (await ReadAsync(
        await client.PostAsJsonAsync($"{V1}/organizations", new { name = $"Org {Guid.NewGuid():N}" }),
        HttpStatusCode.Created)).GetProperty("id").GetInt32();

    protected static Task<HttpResponseMessage> CreateProjectAsync(HttpClient client, int organizationId) =>
        client.PostAsJsonAsync($"{V1}/projects", new { name = "Project", organizationId });

    protected static async Task<int> UserIdAsync(HttpClient client) =>
        (await ReadAsync(await client.GetAsync($"{V1}/users/me"))).GetProperty("id").GetInt32();

    /// <summary>Invites a realm user and accepts as them.</summary>
    protected async Task<HttpClient> JoinAsync(HttpClient owner, int organizationId, string username, string role)
    {
        var address = $"{username}@example.com";
        await ReadAsync(await owner.PostAsJsonAsync(
            $"{V1}/organizations/{organizationId}/invite", new { email = address, role }));
        var member = await Api.ClientForAsync(username);
        await ReadAsync(await member.PostAsJsonAsync(
            $"{V1}/invitations/accept", new { token = Api.Email.TokenFor(address) }));
        return member;
    }

    protected static MultipartFormDataContent Upload(string contentType, string? folder = null)
    {
        var file = new ByteArrayContent([1, 2, 3]);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var form = new MultipartFormDataContent { { file, "file", "upload.bin" } };
        if (folder is not null)
        {
            form.Add(new StringContent(folder), "folder");
        }

        return form;
    }

    protected static string Hmac(string secret, string value) => Convert.ToHexStringLower(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(value)));

    protected Task<HttpResponseMessage> StripeEventAsync(
        string type, object data, string? id = null, string secret = ApiFixture.StripeSecret)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var payload = JsonSerializer.Serialize(new
        {
            id = id ?? $"evt_{Guid.NewGuid():N}",
            @object = "event",
            api_version = Stripe.StripeConfiguration.ApiVersion,
            created = now,
            type,
            data = new { @object = data },
        });
        var request = new HttpRequestMessage(HttpMethod.Post, $"{V1}/webhooks/stripe")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Stripe-Signature", $"t={now},v1={Hmac(secret, $"{now}.{payload}")}");
        return Api.CreateClient().SendAsync(request);
    }
}
