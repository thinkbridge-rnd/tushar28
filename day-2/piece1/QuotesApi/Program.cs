
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Services;

var builder = WebApplication.CreateBuilder(args);

// Services
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddTransient<IQuoteValidator, QuoteValidator>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddTransient<QuoteFactory>();

var app = builder.Build();

app.UseMiddleware<ExceptionMiddleware>();

// Apply migrations
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    await dbContext.Database.MigrateAsync();
}

// Swagger
app.UseSwagger();
app.UseSwaggerUI();

// Endpoints
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();
