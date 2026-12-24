using System.Net;
using System.Net.Http.Json;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.Modules.Organizations;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Users;
using Boilerplate.Modules.Users.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.IntegrationTests;

[Collection("api")]
public sealed class PlatformTests(ApiFixture api) : TestBase(api)
{
    [Fact]
    public async Task Public_endpoints_answer_without_a_token()
    {
        var client = Api.CreateClient();
        foreach (var url in new[]
        {
            "/", "/health", "/health/ping", "/health/live", "/health/ready", "/api/v1/health", "/openapi/v1.json",
            "/docs", "/api/v1/subscriptions/plans",
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(url)).StatusCode);
        }

        await ProblemAsync(await client.GetAsync("/nope"), HttpStatusCode.NotFound, "GENERAL_NOT_FOUND");
    }

    [Fact]
    public async Task Protected_endpoints_need_a_valid_token()
    {
        var client = Api.CreateClient();
        foreach (var url in new[] { "/users/me", "/organizations", "/projects", "/fiscal/tax-info", "/me" })
        {
            await ProblemAsync(await client.GetAsync(V1 + url), HttpStatusCode.Unauthorized, "AUTH_INVALID_TOKEN");
        }

        client.DefaultRequestHeaders.Add("Authorization", "Bearer nonsense");
        await ProblemAsync(await client.GetAsync($"{V1}/projects"), HttpStatusCode.Unauthorized, "AUTH_INVALID_TOKEN");
    }

    [Fact]
    public async Task Profile_is_created_on_first_use_and_updated_partially()
    {
        var bob = await Api.ClientForAsync("bob");
        var me = await ReadAsync(await bob.GetAsync($"{V1}/users/me"));
        Assert.Equal("bob@example.com", me.GetProperty("email").GetString());
        Assert.False(me.GetProperty("is_superuser").GetBoolean());
        Assert.True(me.GetProperty("is_verified").GetBoolean());

        await ReadAsync(await bob.PatchAsJsonAsync($"{V1}/users/me", new { jobTitle = "Dev", company = "Acme" }));
        var updated = await ReadAsync(await bob.PatchAsJsonAsync($"{V1}/users/me", new { bio = "Hi" }));
        Assert.Equal("Dev", updated.GetProperty("job_title").GetString());
        Assert.Equal("Hi", updated.GetProperty("bio").GetString());

        var push = await bob.PostAsJsonAsync($"{V1}/users/me/push-token", new { token = "device" });
        Assert.Equal(HttpStatusCode.NoContent, push.StatusCode);
        await ProblemAsync(await bob.PostAsJsonAsync($"{V1}/users/me/push-token", new { token = "" }),
            HttpStatusCode.UnprocessableEntity, "GENERAL_VALIDATION_ERROR");

        Assert.Equal("bob", (await ReadAsync(await bob.GetAsync($"{V1}/me"))).GetProperty("username").GetString());
    }

    [Fact]
    public async Task User_administration_requires_the_superuser_role()
    {
        var guest = await Api.ClientForAsync("guest");
        var guestId = await UserIdAsync(guest);
        await ProblemAsync(await guest.GetAsync($"{V1}/users/admin/users"),
            HttpStatusCode.Forbidden, "AUTH_INSUFFICIENT_PERMISSIONS");

        var admin = await Api.ClientForAsync("admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{V1}/me/admin")).StatusCode);
        var list = await ReadAsync(await admin.GetAsync(
            $"{V1}/users/admin/users?search=guest&sortBy=email&sortOrder=asc&status=active&role=member"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        await ReadAsync(await admin.GetAsync($"{V1}/users/admin/users/{guestId}"));

        await ReadAsync(await admin.PatchAsJsonAsync($"{V1}/users/admin/users/{guestId}", new { status = "suspended" }));
        await ProblemAsync(await guest.GetAsync($"{V1}/users/me"), HttpStatusCode.Forbidden, "AUTH_ACCOUNT_DISABLED");
        await ReadAsync(await admin.PatchAsJsonAsync($"{V1}/users/admin/users/{guestId}", new { status = "active" }));

        await ProblemAsync(await admin.DeleteAsync($"{V1}/users/admin/users/{await UserIdAsync(admin)}"),
            HttpStatusCode.BadRequest, "USER_CANNOT_DELETE_SELF");
        await ProblemAsync(await admin.GetAsync($"{V1}/users/admin/users/999999"), HttpStatusCode.NotFound, "USER_NOT_FOUND");
    }

    [Fact]
    public async Task A_deleted_user_cannot_come_back_with_the_same_login()
    {
        var manager = await Api.ClientForAsync("manager");
        var id = await UserIdAsync(manager);
        var admin = await Api.ClientForAsync("admin");

        await ReadAsync(await admin.DeleteAsync($"{V1}/users/admin/users/{id}"));
        await ProblemAsync(await manager.GetAsync($"{V1}/users/me"), HttpStatusCode.Forbidden, "AUTH_ACCOUNT_DISABLED");

        // Restore, so other tests can use the account.
        await using var scope = Api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<UsersDbContext>().Users.Where(u => u.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.DeletedAt, (DateTimeOffset?)null)
                .SetProperty(u => u.IsActive, true));
    }

    [Fact]
    public async Task Writes_are_audited_with_their_id_and_author()
    {
        var alice = await Api.ClientForAsync("alice");
        var id = await CreateOrganizationAsync(alice);

        await using var scope = Api.Services.CreateAsyncScope();
        var log = await scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>().AuditLogs
            .SingleAsync(l => l.TableName == "organizations" && l.EntityId == id.ToString());
        Assert.Equal("alice", log.Username);
    }

    [Fact]
    public async Task Chat_relays_the_completion_as_text()
    {
        var alice = await Api.ClientForAsync("alice");
        var response = await alice.PostAsJsonAsync($"{V1}/chat/stream",
            new { messages = new[] { new { role = "user", content = "Hi" } } });
        Assert.Equal("Hello", await response.Content.ReadAsStringAsync());

        await ProblemAsync(await alice.PostAsJsonAsync($"{V1}/chat/stream", new { messages = Array.Empty<object>() }),
            HttpStatusCode.UnprocessableEntity, "GENERAL_VALIDATION_ERROR");
    }

    [Fact]
    public async Task Seeding_is_idempotent_and_matches_keycloak_logins()
    {
        IModule[] modules = [new UsersModule(), new OrganizationsModule()];
        for (var run = 0; run < 2; run++)
        {
            foreach (var module in modules)
            {
                await module.SeedAsync(Api.Services, CancellationToken.None);
            }
        }

        var alice = await Api.ClientForAsync("alice");
        var orgs = (await ReadAsync(await alice.GetAsync($"{V1}/organizations?size=100")))
            .GetProperty("items").EnumerateArray().ToList();
        var demo = Assert.Single(orgs, o => o.GetProperty("slug").GetString() == "demo-workspace");
        Assert.Equal("owner", demo.GetProperty("my_role").GetString());
        Assert.Equal(2, demo.GetProperty("active_projects").GetInt32());

        var demoId = demo.GetProperty("id").GetInt32();
        var projects = (await ReadAsync(await alice.GetAsync($"{V1}/projects?organizationId={demoId}")))
            .GetProperty("items").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList();
        Assert.Equal(2, projects.Count);
        Assert.Contains("Core API", projects);
        Assert.Contains("Customer Portal", projects);

        var bob = await Api.ClientForAsync("bob");
        var bobDemo = await ReadAsync(await bob.GetAsync($"{V1}/organizations/{demoId}"));
        Assert.Equal("member", bobDemo.GetProperty("my_role").GetString());
    }
}
