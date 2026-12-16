
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tests.Authorization.Authentication;

public class TestAuthOptions : AuthenticationSchemeOptions
{
    // Space-separated scopes, the same shape Entra ID puts in the scope claim.
    public string Scope { get; set; } = "quotes.write";
}

public class TestAuthHandler
    : AuthenticationHandler<TestAuthOptions>
{
    public TestAuthHandler(
        IOptionsMonitor<TestAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new[]
        {
            new Claim(
                "http://schemas.microsoft.com/identity/claims/scope",
                Options.Scope),

            new Claim(
                "http://schemas.microsoft.com/identity/claims/objectidentifier",
                "test-user-id")
        };

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);

        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        return Task.FromResult(
            AuthenticateResult.Success(ticket));
    }
}
