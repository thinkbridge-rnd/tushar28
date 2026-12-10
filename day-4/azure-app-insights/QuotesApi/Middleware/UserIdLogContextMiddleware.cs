using System.Diagnostics;
using System.Security.Claims;
using Serilog.Context;

namespace QuotesApi.Middleware;

/// <summary>
/// Gives every log line written during an authenticated request a "UserId"
/// property, and tags the request's span with "enduser.id".
///
/// In Application Insights the property lands in customDimensions, so one
/// user's requests can be followed with
/// <c>traces | where customDimensions.UserId == "..."</c>.
///
/// Must run after UseAuthentication, which is what fills HttpContext.User.
/// Anonymous requests get no UserId.
/// </summary>
public static class UserIdLogContextMiddleware
{
    public const string PropertyName = "UserId";

    // OpenTelemetry semantic convention for the authenticated user.
    public const string SpanTagName = "enduser.id";

    // Entra ID tokens carry the user's object id ("oid"); QuotesApi's own
    // tokens carry the user id in "sub". JwtBearer maps both to these
    // long claim types by default.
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

        // Await inside the using, so the property stays for the whole request.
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
