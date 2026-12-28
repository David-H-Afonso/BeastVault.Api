using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BeastVault.Api.Application.Services;
using BeastVault.Api.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BeastVault.Api.Tests;

public sealed class AuthSessionTests(HouseholdApiFactory factory) : IClassFixture<HouseholdApiFactory>
{
    private static string Unique(string name) => $"{name}-{Guid.NewGuid():N}"[..20];

    private HttpClient Client(string? token = null)
    {
        var client = factory.CreateClient();
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<HttpClient> RegisterAsync(string name, string password = "1")
    {
        var response = await Client().PostAsJsonAsync("/auth/register", new { username = name, password });
        response.EnsureSuccessStatusCode();
        return Client((await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token);
    }

    private async Task<(HttpStatusCode Status, HttpClient? Client)> LoginAsync(string name, string? password)
    {
        var response = await Client().PostAsJsonAsync("/auth/login", new { username = name, password });
        if (!response.IsSuccessStatusCode) return (response.StatusCode, null);
        return (response.StatusCode, Client((await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token));
    }

    [Fact]
    public async Task Email_is_an_optional_second_name_that_nobody_else_can_use()
    {
        string ana = Unique("ana"), eva = Unique("eva"), email = $"{Unique("mail")}@example.test";
        var anaClient = await RegisterAsync(ana);
        var evaClient = await RegisterAsync(eva);

        (await anaClient.PutAsJsonAsync("/auth/email", new { email = $"  {email.ToUpperInvariant()} " })).EnsureSuccessStatusCode();
        var signedIn = await LoginAsync(email.ToUpperInvariant(), "1");
        Assert.Equal(ana, (await signedIn.Client!.GetFromJsonAsync<MeResponse>("/auth/me"))!.Username);

        Assert.Equal(HttpStatusCode.BadRequest, (await evaClient.PutAsJsonAsync("/auth/email", new { email })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await evaClient.PutAsJsonAsync("/auth/username", new { newUsername = email })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await evaClient.PutAsJsonAsync("/auth/email", new { email = "nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client().PostAsJsonAsync("/auth/register", new { username = email, password = "1" })).StatusCode);

        (await anaClient.PutAsJsonAsync("/auth/email", new { email = "" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, "1")).Status);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(ana, "1")).Status);
    }

    [Fact]
    public async Task Registration_is_closed_unless_it_is_enabled()
    {
        await using var closed = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:AllowRegistration"] = null })));
        var name = Unique("out");

        var response = await closed.CreateClient().PostAsJsonAsync("/auth/register", new { username = name, password = "1" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(name, "1")).Status);
    }

    [Fact]
    public async Task Closing_a_session_and_changing_the_password_take_effect_at_once()
    {
        var name = Unique("leo");
        var phone = await RegisterAsync(name);
        var pc = (await LoginAsync(name, "1")).Client!;

        var sessions = await pc.GetFromJsonAsync<List<UserSessionDto>>("/auth/sessions");
        Assert.Equal(2, sessions!.Count);
        Assert.Single(sessions, s => s.IsCurrent);

        Assert.Equal(HttpStatusCode.NoContent, (await pc.DeleteAsync($"/auth/sessions/{sessions.Single(s => !s.IsCurrent).Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/auth/me")).StatusCode);

        var tablet = (await LoginAsync(name, "1")).Client!;
        Assert.Equal(HttpStatusCode.BadRequest, (await pc.PutAsJsonAsync("/auth/password", new { newPassword = "2" })).StatusCode);
        (await pc.PutAsJsonAsync("/auth/password", new { currentPassword = "1", newPassword = "2" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await tablet.GetAsync("/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pc.GetAsync("/auth/me")).StatusCode);

        await pc.PostAsync("/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await pc.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task A_session_cannot_be_closed_by_someone_else()
    {
        var owner = await RegisterAsync(Unique("own"));
        var other = await RegisterAsync(Unique("oth"));
        var id = (await owner.GetFromJsonAsync<List<UserSessionDto>>("/auth/sessions"))!.Single().Id;
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/auth/sessions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task The_administrator_creates_accounts_and_resets_them_closing_their_sessions()
    {
        var admin = (await LoginAsync("Admin", null)).Client!;
        var name = Unique("max");
        var created = await (await admin.PostAsJsonAsync("/auth/admin/users", new { username = name, password = "1" })).Content.ReadFromJsonAsync<UserDto>();
        var user = (await LoginAsync(name, "1")).Client!;
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PutAsJsonAsync($"/auth/admin/users/{created!.Id}/password", new { newPassword = "9" })).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/auth/admin/users/{created.Id}/password", new { newPassword = "" })).StatusCode);
        (await admin.PutAsJsonAsync($"/auth/admin/users/{created.Id}/password", new { newPassword = "2" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(name, "2")).Status);
    }

    [Fact]
    public async Task Attempts_are_limited_per_account()
    {
        var name = Unique("bot");
        for (var i = 0; i < LoginThrottle.AttemptsPerWindow; i++)
        {
            var client = Client();
            client.DefaultRequestHeaders.Add("X-Real-IP", $"10.0.0.{i}");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/auth/login", new { username = name, password = "x" })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(name.ToUpperInvariant(), "x")).Status);
    }
}
