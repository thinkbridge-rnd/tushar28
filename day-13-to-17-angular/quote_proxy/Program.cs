using Azure.Core;
using Azure.Identity;
using QuotesProxy;

var builder = WebApplication.CreateBuilder(args);

var apiBaseUrl = builder.Configuration["QuotesApi:BaseUrl"]
    ?? throw new InvalidOperationException("QuotesApi:BaseUrl is missing.");

// The proxy proves who it is with its managed identity. There is no client secret to store or leak.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<TokenCredential, DevTokenCredential>();
}
else
{
    var clientId = builder.Configuration["ManagedIdentityClientId"]
        ?? throw new InvalidOperationException("ManagedIdentityClientId is missing.");
    builder.Services.AddSingleton<TokenCredential>(
        new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId)));
}

builder.Services.AddHttpClient<QuotesForwarder>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = Timeout.InfiniteTimeSpan; // QuotesForwarder sets one deadline for the whole call
});
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health");

// The list is public.
app.MapGet("/api/quotes", (HttpContext context, QuotesForwarder forwarder) =>
    forwarder.ForwardAsync(context, userId: null));

// Everything else needs a signed-in user.
app.MapPost("/api/quotes", ForwardForUser);
app.MapGet("/api/quotes/{id:int}", ForwardForUser);
app.MapDelete("/api/quotes/{id:int}", ForwardForUser);

app.Run();

static Task ForwardForUser(HttpContext context, QuotesForwarder forwarder)
{
    if (SignedInUser.GetId(context.Request) is { } userId) return forwarder.ForwardAsync(context, userId);

    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    return Task.CompletedTask;
}
