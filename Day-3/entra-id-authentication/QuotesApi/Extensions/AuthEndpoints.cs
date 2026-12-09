
using Microsoft.AspNetCore.Mvc;
using QuotesApi.DTOs.Auth;
using QuotesApi.Services.Auth;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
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


        group.MapGet("/debug/tokens", async (AppDbContext context) =>
        {
            var tokens = await context.RefreshTokens
                .OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id,
                    x.UserId,
                    x.FamilyId,
                    x.ExpiresAt,
                    x.RevokedAt,
                    IsReplaced = x.ReplacedByToken != null
                })
                .ToListAsync();

            return Results.Ok(tokens);
        })
        .WithTags("Authentication");


        return app;
    }
}
