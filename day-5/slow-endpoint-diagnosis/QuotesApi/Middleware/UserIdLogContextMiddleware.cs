using System.Diagnostics;
using System.Security.Claims;
using Serilog.Context;

namespace QuotesApi.Middleware;

public static class UserIdLogContextMiddleware
{
    public const string PropertyName = "UserId";

    public const string SpanTagName = "enduser.id";

    // JwtBearer maps Entra's "oid" and our own "sub" to these long claim types by default.
    private const string ObjectIdClaimType =
        "http://schemas.microsoft.com/identity/claims/objectidentifier";

    public static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var userId = GetUserId(context.User);

        if (userId is null)
        {
            await next(context);
            return;
        }

        Activity.Current?.SetTag(SpanTagName, userId);

        using (LogContext.PushProperty(PropertyName, userId))
        {
            await next(context);
        }
    }

    public static string? GetUserId(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = user.FindFirstValue(ObjectIdClaimType)
            ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue("oid")
            ?? user.FindFirstValue("sub");

        return string.IsNullOrEmpty(userId) ? null : userId;
    }

    public static IApplicationBuilder UseUserIdLogContext(this IApplicationBuilder app)
    {
        return app.Use(InvokeAsync);
    }
}
