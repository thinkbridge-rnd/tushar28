using System.Text.Json;

namespace QuotesProxy;

/// <summary>
/// Reads the signed-in user from x-ms-client-principal, which Static Web Apps adds to /api calls.
/// The header is not signed. It can be trusted only while this app is linked to the Static Web App,
/// because the link makes Azure refuse calls that come from anywhere else.
/// </summary>
public static class SignedInUser
{
    private record ClientPrincipal(string? UserId, string[]? UserRoles);

    /// <summary>The user's id, or null when nobody is signed in or the header is unreadable.</summary>
    public static string? GetId(HttpRequest request)
    {
        var header = request.Headers["x-ms-client-principal"].ToString();
        if (header.Length == 0) return null;

        try
        {
            var principal = JsonSerializer.Deserialize<ClientPrincipal>(
                Convert.FromBase64String(header), JsonSerializerOptions.Web);

            var signedIn = principal?.UserRoles?.Contains("authenticated") == true;
            return signedIn && !string.IsNullOrWhiteSpace(principal!.UserId) ? principal.UserId : null;
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return null;
        }
    }
}
