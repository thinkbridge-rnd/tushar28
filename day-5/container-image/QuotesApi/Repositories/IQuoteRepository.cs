
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{
    Task<List<Quote>> GetAllAsync(
        int page,
        int size,
        CancellationToken cancellationToken
    );

    Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken
    );

    /// <summary>Every quote whose id is in <paramref name="ids"/>, in one query.</summary>
    Task<List<Quote>> GetByIdsAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken
    );

    Task<Quote> CreateAsync(
        Quote quote,
        CancellationToken cancellationToken
    );

    Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken
    );
}
