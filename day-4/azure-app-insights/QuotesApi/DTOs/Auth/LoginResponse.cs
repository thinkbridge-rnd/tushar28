
using System.Text.Json.Serialization;

namespace QuotesApi.DTOs.Auth;

public record LoginResponse(
    [property: JsonPropertyName("access_token")]
    string AccessToken,

    [property: JsonPropertyName("refresh_token")]
    string RefreshToken,

    [property: JsonPropertyName("expires_in")]
    int ExpiresIn
);
