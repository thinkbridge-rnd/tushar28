
using Microsoft.AspNetCore.Mvc;
using QuotesApi.DTOs.Auth;
using QuotesApi.Services.Auth;
namespace QuotesApi.Extensions;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        // Login
        group.MapPost("/login", async (
            [FromBody] LoginRequest request,
            IAuthService authService) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.BadRequest(new
                {
                    message = "Email and password are required."
                });
            }

            var result = await authService.LoginAsync(request);

            if (result is null)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(result);
        })
        .WithName("Login")
        .WithTags("Authentication");

        // Refresh
        group.MapPost("/refresh", async (
            [FromBody] RefreshRequest request,
            IAuthService authService) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                return Results.BadRequest(new
                {
                    message = "Refresh token is required."
                });
            }

            var result = await authService.RefreshAsync(request);

            if (result is null)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(result);
        })
        .WithName("RefreshToken")
        .WithTags("Authentication");

        return app;
    }
}
