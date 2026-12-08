using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class CollectionRepository(AppDbContext db)
    : ICollectionRepository
{
    public async Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await db.Collections
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<List<Collection>> GetAllAsync(
    CancellationToken cancellationToken = default)
    {
        return await db.Collections
            .Include(x => x.Items)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken = default)
    {
        await db.Collections.AddAsync(collection, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken = default)
    {
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken = default)
    {
        db.Collections.Remove(collection);

        await db.SaveChangesAsync(cancellationToken);
    }
}