using System.Net;
using System.Net.Http.Json;

namespace Boilerplate.IntegrationTests;

[Collection("api")]
public sealed class TenancyTests(ApiFixture api) : TestBase(api)
{
    [Fact]
    public async Task Another_tenant_sees_nothing()
    {
        var alice = await Api.ClientForAsync("alice");
        var org = await CreateOrganizationAsync(alice);
        var project = (await ReadAsync(await CreateProjectAsync(alice, org), HttpStatusCode.Created))
            .GetProperty("id").GetInt32();
        var bob = await Api.ClientForAsync("bob");

        foreach (var url in new[] { $"/organizations/{org}", $"/organizations/{org}/members", $"/projects/{project}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync(V1 + url)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await CreateProjectAsync(bob, org)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await bob.PutAsJsonAsync($"{V1}/projects/{project}", new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"{V1}/projects/{project}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"{V1}/organizations/{org}")).StatusCode);
        var list = await ReadAsync(await bob.GetAsync($"{V1}/projects?organizationId={org}"));
        Assert.Equal(0, list.GetProperty("total").GetInt32());

        // Superusers get no shortcut into a tenant.
        var admin = await Api.ClientForAsync("admin");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{V1}/projects/{project}")).StatusCode);
    }

    [Fact]
    public async Task Organization_and_project_lifecycle()
    {
        var alice = await Api.ClientForAsync("alice");
        var org = await CreateOrganizationAsync(alice);
        await ReadAsync(await alice.PutAsJsonAsync($"{V1}/organizations/{org}", new { description = "About" }));
        var list = await ReadAsync(await alice.GetAsync($"{V1}/organizations?size=100"));
        Assert.Contains(list.GetProperty("items").EnumerateArray(), o => o.GetProperty("id").GetInt32() == org
            && o.GetProperty("my_role").GetString() == "owner");

        var project = (await ReadAsync(await CreateProjectAsync(alice, org), HttpStatusCode.Created))
            .GetProperty("id").GetInt32();
        await ReadAsync(await alice.PutAsJsonAsync($"{V1}/projects/{project}", new { name = "Renamed" }));
        var found = await ReadAsync(await alice.GetAsync($"{V1}/projects/{project}"));
        Assert.Equal("Renamed", found.GetProperty("name").GetString());
        Assert.Equal(org, found.GetProperty("organization_id").GetInt32());
        var page = await ReadAsync(await alice.GetAsync($"{V1}/projects?organizationId={org}"));
        Assert.Equal(1, page.GetProperty("total").GetInt32());

        await ReadAsync(await alice.DeleteAsync($"{V1}/projects/{project}"));
        var after = await ReadAsync(await alice.GetAsync($"{V1}/organizations/{org}"));
        Assert.Equal(0, after.GetProperty("active_projects").GetInt32());
        await ReadAsync(await alice.DeleteAsync($"{V1}/organizations/{org}"));
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"{V1}/organizations/{org}")).StatusCode);
    }

    [Fact]
    public async Task Viewers_read_but_cannot_change_anything()
    {
        var alice = await Api.ClientForAsync("alice");
        var org = await CreateOrganizationAsync(alice);
        var project = (await ReadAsync(await CreateProjectAsync(alice, org), HttpStatusCode.Created))
            .GetProperty("id").GetInt32();
        var viewer = await JoinAsync(alice, org, "bob", "viewer");

        await ReadAsync(await viewer.GetAsync($"{V1}/projects/{project}"));
        foreach (var response in new[]
        {
            await CreateProjectAsync(viewer, org),
            await viewer.PutAsJsonAsync($"{V1}/projects/{project}", new { name = "x" }),
            await viewer.DeleteAsync($"{V1}/projects/{project}"),
            await viewer.PutAsJsonAsync($"{V1}/organizations/{org}", new { name = "x" }),
            await viewer.PostAsJsonAsync($"{V1}/organizations/{org}/invite", new { email = "guest@example.com" }),
        })
        {
            await ProblemAsync(response, HttpStatusCode.Forbidden, "AUTH_INSUFFICIENT_PERMISSIONS");
        }
    }

    [Fact]
    public async Task Invitations_work_once_and_only_for_the_invited_address()
    {
        var alice = await Api.ClientForAsync("alice");
        var org = await CreateOrganizationAsync(alice);
        var invite = $"{V1}/organizations/{org}/invite";
        await ReadAsync(await alice.PostAsJsonAsync(invite, new { email = "Bob@Example.com" }));
        await ProblemAsync(await alice.PostAsJsonAsync(invite, new { email = "bob@example.com" }),
            HttpStatusCode.BadRequest, "INVITATION_ALREADY_SENT");
        var token = Api.Email.TokenFor("bob@example.com");

        var guest = await Api.ClientForAsync("guest");
        await ProblemAsync(await guest.PostAsJsonAsync($"{V1}/invitations/accept", new { token }),
            HttpStatusCode.NotFound, "INVITATION_NOT_FOUND");

        var bob = await Api.ClientForAsync("bob");
        await ReadAsync(await bob.PostAsJsonAsync($"{V1}/invitations/accept", new { token }));
        await ProblemAsync(await bob.PostAsJsonAsync($"{V1}/invitations/accept", new { token }),
            HttpStatusCode.NotFound, "INVITATION_NOT_FOUND");
        await ProblemAsync(await alice.PostAsJsonAsync(invite, new { email = "bob@example.com" }),
            HttpStatusCode.BadRequest, "MEMBER_ALREADY_EXISTS");

        var members = (await ReadAsync(await alice.GetAsync($"{V1}/organizations/{org}/members")))
            .GetProperty("items").EnumerateArray().ToList();
        int MemberId(string email) => members.Single(m => m.GetProperty("user").GetProperty("email").GetString() == email)
            .GetProperty("id").GetInt32();
        await ProblemAsync(await alice.DeleteAsync($"{V1}/organizations/{org}/members/{MemberId("alice@example.com")}"),
            HttpStatusCode.BadRequest, "MEMBER_IS_OWNER");
        await ProblemAsync(await alice.DeleteAsync($"{V1}/organizations/{org}/members/999999"),
            HttpStatusCode.NotFound, "MEMBER_NOT_FOUND");
        await ReadAsync(await alice.DeleteAsync($"{V1}/organizations/{org}/members/{MemberId("bob@example.com")}"));
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"{V1}/organizations/{org}")).StatusCode);
    }

    [Fact]
    public async Task The_project_limit_holds_under_parallel_requests()
    {
        var alice = await Api.ClientForAsync("alice");
        var org = await CreateOrganizationAsync(alice);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => CreateProjectAsync(alice, org)));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Forbidden));
        var list = await ReadAsync(await alice.GetAsync($"{V1}/projects?organizationId={org}"));
        Assert.Equal(3, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Files_are_private_to_their_owner()
    {
        var alice = await Api.ClientForAsync("alice");
        var bob = await Api.ClientForAsync("bob");
        var uploaded = await ReadAsync(await alice.PostAsync($"{V1}/uploads/file", Upload("application/pdf", "documents")));
        var key = uploaded.GetProperty("key").GetString()!;

        await ReadAsync(await alice.PostAsJsonAsync($"{V1}/uploads/download-url", new { key }));
        await ProblemAsync(await bob.PostAsJsonAsync($"{V1}/uploads/download-url", new { key }),
            HttpStatusCode.Forbidden, "AUTH_INSUFFICIENT_PERMISSIONS");
        HttpRequestMessage Delete() => new(HttpMethod.Delete, $"{V1}/uploads/file") { Content = JsonContent.Create(new { key }) };
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.SendAsync(Delete())).StatusCode);
        await ReadAsync(await alice.SendAsync(Delete()));
        Assert.DoesNotContain(key, Api.Storage.Files.Keys);

        await ReadAsync(await alice.PostAsJsonAsync($"{V1}/uploads/presigned-url",
            new { filename = "a.png", contentType = "image/png" }));
        await ProblemAsync(await alice.PostAsJsonAsync($"{V1}/uploads/presigned-url",
            new { filename = "a.html", contentType = "text/html" }), HttpStatusCode.BadRequest, "FILE_TYPE_NOT_ALLOWED");
        await ProblemAsync(await alice.PostAsync($"{V1}/uploads/file", Upload("application/pdf", "org-logos")),
            HttpStatusCode.BadRequest, "FOLDER_NOT_ALLOWED");
    }

    [Fact]
    public async Task Avatars_and_logos_replace_the_previous_file()
    {
        var alice = await Api.ClientForAsync("alice");
        var org = await CreateOrganizationAsync(alice);

        async Task ReplaceAsync(string url, string field, string prefix)
        {
            var first = (await ReadAsync(await alice.PostAsync(url, Upload("image/png")))).GetProperty(field).GetString()!;
            await ReadAsync(await alice.PostAsync(url, Upload("image/webp")));
            Assert.DoesNotContain(first["https://files.test/".Length..], Api.Storage.Files.Keys);
            Assert.StartsWith($"https://files.test/{prefix}/", first, StringComparison.Ordinal);
            await ReadAsync(await alice.DeleteAsync(url));
        }

        await ReplaceAsync($"{V1}/users/profile/image", "avatar_url", "avatars");
        await ReplaceAsync($"{V1}/uploads/avatar", "avatar_url", "avatars");
        await ReplaceAsync($"{V1}/organizations/{org}/logo", "logo_url", "org-logos");
        await ProblemAsync(await alice.PostAsync($"{V1}/users/profile/image", Upload("application/pdf")),
            HttpStatusCode.BadRequest, "FILE_TYPE_NOT_ALLOWED");
    }
}
