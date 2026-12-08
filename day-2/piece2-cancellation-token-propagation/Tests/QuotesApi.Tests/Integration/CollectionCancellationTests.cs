
using System.Net.Http.Json;
using QuotesApi.DTOs.Collections;
using Xunit;

namespace QuotesApi.Tests.Integration;

public class CollectionCancellationTests
{
    [Fact]
    public async Task CreateCollection_WhenRequestIsCancelled_DoesNotCompleteOperation()
    {
        // Arrange
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        using var cts = new CancellationTokenSource();

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/collections"
        )
        {
            Content = JsonContent.Create(
                new CreateCollectionRequest(
                    "Cancellation Test",
                    1
                )
            )
        };

        // Act: Start the actual HTTP request.
        var requestTask = client.SendAsync(
            request,
            cts.Token
        );

        // Wait until the fake repository starts processing.
        await factory.FakeRepository.AddStarted.Task
            .WaitAsync(TimeSpan.FromSeconds(5));

        // Cancel the HTTP request while the repository is processing.
        cts.Cancel();

        // Assert: The HTTP request is cancelled.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () =>
            {
                await requestTask;
            }
        );

        // Assert: Cancellation reached the repository.
        await factory.FakeRepository.CancellationObserved.Task
            .WaitAsync(TimeSpan.FromSeconds(5));

        // Assert: The operation never completed.
        Assert.False(
            factory.FakeRepository.OperationCompleted
        );
    }
}
