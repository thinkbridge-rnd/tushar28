
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public class FakeCollectionRepository : ICollectionRepository
{
    public TaskCompletionSource<bool> AddStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource<bool> CancellationObserved { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool OperationCompleted { get; private set; }

    public async Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        AddStarted.TrySetResult(true);

        try
        {
            // Simulate a database operation that never finishes
            // unless cancellation is requested.
            await Task.Delay(
                Timeout.Infinite,
                cancellationToken
            );

            OperationCompleted = true;
        }
        catch (OperationCanceledException)
        {
            CancellationObserved.TrySetResult(true);
            throw;
        }
    }

    public Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public Task<List<Collection>> GetAllAsync(
        CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
