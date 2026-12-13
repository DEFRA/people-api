using System.Security.Claims;
using System.Text.Encodings.Web;
using Defra_People_API.Cache;
using Defra_People_API.Services.Graph;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace defra.people_api_tests.Endpoints;

// Starts the real application in memory. Entra sign-in is replaced by a test scheme that reads the caller's
// roles from the X-Test-Roles header, and Graph and the cache are mocked, so no external service is needed.
public class PeopleApiFactory : WebApplicationFactory<Program>
{
    public const string TestScheme = "Test";

    public Mock<IGraphService> Graph { get; } = new();
    public Mock<IUserCache> Cache { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("AzureAd:Instance", "https://login.microsoftonline.com/");
        builder.UseSetting("AzureAd:TenantId", "00000000-0000-0000-0000-000000000001");
        builder.UseSetting("AzureAd:ClientId", "00000000-0000-0000-0000-000000000002");
        builder.UseSetting("AzureAd:Audience", "api://00000000-0000-0000-0000-000000000002");

        builder.ConfigureServices(services =>
        {
            services.AddAuthentication(TestScheme)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestScheme, _ => { });
            services.AddSingleton(Graph.Object);
            services.AddSingleton(Cache.Object);
            services.AddScoped(_ => Graph.Object);
        });
    }
}

public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Roles", out var roles))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = roles.ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(role => new Claim(ClaimTypes.Role, role))
            .Append(new Claim(ClaimTypes.Name, "test-caller"));
        var identity = new ClaimsIdentity(claims, PeopleApiFactory.TestScheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), PeopleApiFactory.TestScheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
