
using System.Text.Json.Serialization;

namespace QuotesApi.DTOs.Auth;

public record RefreshRequest(
    [property: JsonPropertyName("refresh_token")]
    string RefreshToken
);
