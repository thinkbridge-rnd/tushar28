using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Logs;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs;
using QuotesApi.Middleware;

namespace Quotes.Tests.Integration.Logging;

/// <summary>
/// Checks what OpenTelemetry's log pipeline receives, which is what the
/// Azure Monitor exporter sends to Application Insights. Serilog only
/// forwards events there because Program.cs passes writeToProviders: true;
/// the log properties become customDimensions in the "traces" table.
/// </summary>
public class OpenTelemetryLogExportTests : IntegrationTestBase
{
    private readonly CollectingExporter _exporter = new();
    private readonly HttpClient _client;

    public OpenTelemetryLogExportTests()
    {
        _client = Factory
            .WithWebHostBuilder(builder =>
            {
                // The endpoint's "Quote created" line is Information.
                builder.UseSetting("Serilog:MinimumLevel:Default", "Information");
                builder.ConfigureTestServices(services =>
                    services.AddOpenTelemetry().WithLogging(logging =>
                        logging.AddProcessor(
                            new SimpleLogRecordExportProcessor(_exporter))));
            })
            .CreateClient();
    }

    [Fact]
    public async Task AuthenticatedRequest_LogsReachOpenTelemetry_WithUserIdAndTraceId()
    {
        const string userId = "user-abc";
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestTokens.Create(userId));

        var response = await _client.PostAsJsonAsync(
            "/api/quotes",
            new CreateQuoteRequest
            {
                Author = "Seneca",
                Text = "We suffer more in imagination than in reality."
            });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = _exporter.Records.Should().ContainSingle(r =>
            r.MessageTemplate == "Quote {QuoteId} created by {Author}").Subject;

        created.Attributes.Should().ContainKey(UserIdLogContextMiddleware.PropertyName)
            .WhoseValue.Should().Be(userId);
        created.Attributes.Should().ContainKey("Author")
            .WhoseValue.Should().Be("Seneca");
        created.Attributes.Should().ContainKey(TraceIdLogContextMiddleware.PropertyName)
            .WhoseValue.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ForbiddenRequest_RequestSummaryLine_CarriesUserId()
    {
        // No quotes.write scope: refused before the endpoint runs, so the
        // request summary is the only line this request writes.
        const string userId = "reader-without-scope";
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestTokens.Create(userId, scope: null));

        var response = await _client.PostAsJsonAsync(
            "/api/quotes",
            new CreateQuoteRequest { Author = "Seneca", Text = "Some quote text here." });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var summary = _exporter.Records.Should().ContainSingle(r =>
            r.MessageTemplate != null
            && r.MessageTemplate.StartsWith("HTTP {RequestMethod} {RequestPath}")).Subject;

        summary.Attributes.Should().ContainKey(UserIdLogContextMiddleware.PropertyName)
            .WhoseValue.Should().Be(userId);
        summary.Attributes.Should().ContainKey("StatusCode")
            .WhoseValue.Should().Be("403");
    }

    [Fact]
    public async Task AnonymousRequest_LogsHaveNoUserId()
    {
        await _client.GetAsync("/api/quotes/99999");

        var notFound = _exporter.Records.Should().ContainSingle(r =>
            r.MessageTemplate == "Quote {QuoteId} was not found").Subject;

        notFound.Attributes.Should().NotContainKey(UserIdLogContextMiddleware.PropertyName);
    }

    private sealed record ExportedLog(
        string? MessageTemplate,
        IReadOnlyDictionary<string, string?> Attributes);

    /// <summary>
    /// Copies each record when it is exported: the SDK reuses LogRecord
    /// instances, so holding on to them would show later records' data.
    /// </summary>
    private sealed class CollectingExporter : BaseExporter<LogRecord>
    {
        private readonly ConcurrentQueue<ExportedLog> _records = new();

        public IReadOnlyCollection<ExportedLog> Records => _records.ToArray();

        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var record in batch)
            {
                var attributes = (record.Attributes ?? [])
                    .GroupBy(a => a.Key)
                    .ToDictionary(g => g.Key, g => g.Last().Value?.ToString());

                attributes.TryGetValue("{OriginalFormat}", out var template);

                _records.Enqueue(new ExportedLog(template ?? record.Body, attributes));
            }

            return ExportResult.Success;
        }
    }
}
