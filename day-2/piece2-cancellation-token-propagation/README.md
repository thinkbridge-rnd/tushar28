# Day 2 – Piece 2: Cancellation Token Propagation

## Objective
Implement cancellation support across Minimal API endpoints, repositories, and EF Core so ongoing operations can stop when an HTTP request is cancelled.

## 1. Cancellation-aware endpoint

```csharp
group.MapPost("/", async (
    CreateCollectionRequest request,
    ICollectionRepository repository,
    CancellationToken cancellationToken) =>
{
    var collection = new Collection(
        request.Name,
        request.OwnerId
    );

    await repository.AddAsync(
        collection,
        cancellationToken
    );

    return Results.Created(
        $"/api/collections/{collection.Id}",
        collection
    );
});
```

## 2. Cancellation-aware repository

```csharp
public async Task AddAsync(
    Collection collection,
    CancellationToken cancellationToken)
{
    await db.Collections.AddAsync(
        collection,
        cancellationToken
    );

    await db.SaveChangesAsync(cancellationToken);
}
```

## 3. Integration Test

`CreateCollection_WhenRequestIsCancelled_DoesNotCompleteOperation`

- Starts an actual HTTP request using `WebApplicationFactory`.
- Uses a fake repository to simulate long-running I/O.
- Cancels the request while processing.
- Verifies that cancellation reaches the repository.
- Confirms that the operation does not complete.

## 4. Test Results

```text
Total: 1
Failed: 0
Succeeded: 1
Skipped: 0

Build succeeded.
```

## Concepts Covered
- CancellationToken and RequestAborted
- Async/Await
- EF Core cancellation
- WebApplicationFactory
- Integration testing
- Fake repositories and TaskCompletionSource

**Status:** Completed – All tests passed.