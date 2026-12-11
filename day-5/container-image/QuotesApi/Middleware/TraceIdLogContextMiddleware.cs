using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Middleware;

/// <summary>Copies the W3C trace id into TraceIdentifier so logs and responses share one id.</summary>
public static class TraceIdLogContextMiddleware
{
    public const string PropertyName = "TraceId";

    public static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (Activity.Current is { } activity)
        {
            context.TraceIdentifier = activity.TraceId.ToHexString();
        }

        using (LogContext.PushProperty(PropertyName, context.TraceIdentifier))
        {
            await next(context);
        }
    }

    public static IApplicationBuilder UseTraceIdLogContext(this IApplicationBuilder app)
    {
        return app.Use(InvokeAsync);
    }
}
