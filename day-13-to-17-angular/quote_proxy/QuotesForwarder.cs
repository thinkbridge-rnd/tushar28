using System.Net;
using System.Net.Http.Headers;
using Azure.Core;
using Azure.Identity;

namespace QuotesProxy;

/// <summary>Sends a request to the Quotes API with this app's own token, and copies back the answer.</summary>
public class QuotesForwarder(
    HttpClient http, TokenCredential credential, IConfiguration configuration, ILogger<QuotesForwarder> logger)
{
    /// <summary>Covers getting the token AND calling the API: Static Web Apps gives up on /api calls after 45 s.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(40);

    private readonly TokenRequestContext _tokenRequest = new([configuration["QuotesApi:Scope"]!]);

    public async Task ForwardAsync(HttpContext context, string? userId)
    {
        var incoming = context.Request;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        deadline.CancelAfter(Deadline);
        var cancellationToken = deadline.Token;

        // A new request, not a copy: no browser header (Authorization, X-User-Id, cookies) gets through.
        using var request = new HttpRequestMessage(
            new HttpMethod(incoming.Method), $"{incoming.Path}{incoming.QueryString}");
        if (userId is not null) request.Headers.Add("X-User-Id", userId);
        if (HttpMethods.IsPost(incoming.Method))
        {
            request.Content = new StreamContent(incoming.Body);
            if (MediaTypeHeaderValue.TryParse(incoming.ContentType, out var contentType))
                request.Content.Headers.ContentType = contentType;
        }

        try
        {
            // The credential caches the token and renews it before it expires.
            var token = await credential.GetTokenAsync(_tokenRequest, cancellationToken);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

            using var response = await http.SendAsync(request, cancellationToken);

            if (IsProxyRefused(incoming.Method, response.StatusCode))
            {
                logger.LogError("The Quotes API refused the proxy's own token ({Status}).", (int)response.StatusCode);
                context.Response.StatusCode = StatusCodes.Status502BadGateway;
                return;
            }

            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.Headers.Location = response.Headers.Location?.ToString();
            if (response.Content.Headers.ContentType is { } type) context.Response.ContentType = type.ToString();
            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (body.Length > 0) await context.Response.Body.WriteAsync(body, cancellationToken);
        }
        catch (AuthenticationFailedException e)
        {
            logger.LogError(e, "Could not get a token for the Quotes API.");
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
        }
        catch (HttpRequestException e)
        {
            logger.LogError(e, "Could not reach the Quotes API.");
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            logger.LogError("No answer within {Seconds} s (token and API call together).", Deadline.TotalSeconds);
            context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
        }
    }

    /// <summary>
    /// The user is already checked, so a 401 or 403 here means OUR token was refused. Passing it on
    /// would tell a signed-in user to sign in again. The exception is DELETE, where 403 is the API
    /// saying "not your quote".
    /// </summary>
    private static bool IsProxyRefused(string method, HttpStatusCode status) =>
        status == HttpStatusCode.Unauthorized
        || (status == HttpStatusCode.Forbidden && !HttpMethods.IsDelete(method));
}
