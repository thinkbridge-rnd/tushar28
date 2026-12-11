using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace Quotes.Tests.Integration.SqlServer.Infrastructure;

public static class TestTokens
{
    public const string WriteScope = "quotes.write";

    public static string Create(string objectId, string? scope = WriteScope)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, objectId),
            new("oid", objectId)
        };

        if (scope is not null)
        {
            claims.Add(new Claim("scp", scope));
        }

        var key = new SymmetricSecurityKey(
            Convert.FromBase64String(SqlServerQuotesApiFactory.TestJwtSecretKey));

        // JwtBearer checks lifetime against real time, so use DateTime.UtcNow, not the fake clock.
        var token = new JwtSecurityToken(
            issuer: "QuotesApi",
            audience: "QuotesApiClient",
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(
                key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
