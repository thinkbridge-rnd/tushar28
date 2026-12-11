using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Middleware;

/// <summary>
/// Gives every log line written during a request the same "TraceId" property.
///
/// The id is the W3C trace id of the request's Activity, copied into
/// HttpContext.TraceIdentifier, so one id is used everywhere:
/// - the "TraceId" property pushed here (what log sinks index and search on);
/// - Serilog's built-in {TraceId} in the console output template;
/// - the "traceId" ExceptionMiddleware returns in a 500 response;
/// - the operation id Application Insights uses for the request.
/// Without that copy, TraceIdentifier is ASP.NET's connection-based id
/// ("0HN...:00000001") and the console would show a different value
/// from the one pushed here.
/// </summary>
public static class TraceIdLogContextMiddleware
{
    public const string PropertyName = "TraceId";

    public static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (Activity.Current is { } activity)
        {
            context.TraceIdentifier = activity.TraceId.ToHexString();
        }

        // Await inside the using, so the property is popped only after the
        // rest of the pipeline has finished, not when it first yields.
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
