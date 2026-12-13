using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Graph.Models;
using Moq;

namespace defra.people_api_tests.Endpoints;

public class EndpointRoutingTests : IClassFixture<PeopleApiFactory>
{
    private const string ReadRole = "People.Read";
    private const string AdminRole = "People.Admin";

    private readonly PeopleApiFactory _factory;

    public EndpointRoutingTests(PeopleApiFactory factory)
    {
        _factory = factory;
        _factory.Graph.Reset();
        _factory.Cache.Reset();
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string? roles = null, string? state = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (roles != null) request.Headers.Add("X-Test-Roles", roles);
        if (state != null) request.Headers.Add("X-State", state);
        return request;
    }

    [Fact]
    public async Task SwaggerUi_IsNotServedOutsideDevelopment_EvenWhenSwaggerIsEnabled()
    {
        var client = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Swagger:Enabled"] = "true" }))).CreateClient();

        var document = await client.SendAsync(Request(HttpMethod.Get, "/swagger/v1/swagger.json", ReadRole));
        var ui = await client.SendAsync(Request(HttpMethod.Get, "/swagger/index.html", ReadRole));

        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ui.StatusCode);
    }

    [Fact]
    public async Task Root_IsAnonymous_AndReturnsGreeting()
    {
        var response = await _factory.CreateClient().GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Hello World!", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/health/live")]
    public async Task LivenessCheck_IsAnonymous_AndHealthy(string url)
    {
        var response = await _factory.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/getusers/by-sid/abc")]
    [InlineData("/admin/dump-cache")]
    public async Task ProtectedGet_WithoutCredentials_Returns401(string url)
    {
        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, url));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetUserBySid_WithoutState_Returns400()
    {
        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, "/getusers/by-sid/abc", ReadRole));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        _factory.Graph.Verify(g => g.GetUserBySID(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task GetUserBySid_AsReader_ReturnsUsersAndEchoesState()
    {
        _factory.Graph.Setup(g => g.GetUserBySID("abc", false))
            .ReturnsAsync(new[] { new User { Id = "1", DisplayName = "Test User" } });

        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, "/getusers/by-sid/abc", ReadRole, "state-1"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("state-1", response.Headers.GetValues("X-State").Single());
        Assert.Contains("Test User", await response.Content.ReadAsStringAsync());
        _factory.Graph.Verify(g => g.GetUserBySID("abc", false), Times.Once);
    }

    [Fact]
    public async Task GetUserBySid_AsAdmin_IsAllowed_BecauseAdminIncludesRead()
    {
        _factory.Graph.Setup(g => g.GetUserBySID("abc", false)).ReturnsAsync(Array.Empty<User>());

        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, "/getusers/by-sid/abc", AdminRole, "s"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetUserBySid_WithUnrelatedRole_Returns403()
    {
        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, "/getusers/by-sid/abc", "Other.Role", "s"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DumpCache_AsReader_Returns403()
    {
        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, "/admin/dump-cache", ReadRole, "s"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        _factory.Cache.Verify(c => c.DumpCache(), Times.Never);
    }

    [Fact]
    public async Task DumpCache_AsAdmin_ReturnsCachedUsers()
    {
        _factory.Cache.Setup(c => c.DumpCache())
            .ReturnsAsync((IEnumerable<User>?)new[] { new User { Id = "1", DisplayName = "Cached User" } });

        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Get, "/admin/dump-cache", AdminRole, "s"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cached User", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PurgeCache_AsReader_Returns403()
    {
        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Post, "/admin/purge-cache", ReadRole, "s"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        _factory.Cache.Verify(c => c.PurgeCache(), Times.Never);
    }

    [Fact]
    public async Task PurgeCache_AsAdmin_PurgesAndConfirms()
    {
        _factory.Cache.Setup(c => c.PurgeCache()).Returns(Task.CompletedTask);

        var response = await _factory.CreateClient().SendAsync(Request(HttpMethod.Post, "/admin/purge-cache", AdminRole, "s"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cache purged successfully", await response.Content.ReadAsStringAsync());
        _factory.Cache.Verify(c => c.PurgeCache(), Times.Once);
    }
}
