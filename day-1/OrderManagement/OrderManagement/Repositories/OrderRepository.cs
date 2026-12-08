
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderManagement.Data;
using OrderManagement.Models;

namespace OrderManagement.Repositories;

public class OrderRepository : IOrderRepository
{
    private readonly AppDbContext _context;
    private IDbContextTransaction? _transaction;

    public OrderRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Customer?> GetCustomerByIdAsync(
        int customerId,
        CancellationToken cancellationToken)
    {
        return await _context.Customers
            .FirstOrDefaultAsync(
                c => c.Id == customerId,
                cancellationToken);
    }

    public async Task<List<Product>> GetProductsByIdsAsync(
        List<int> productIds,
        CancellationToken cancellationToken)
    {
        return await _context.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task AddOrderAsync(
        Order order,
        CancellationToken cancellationToken)
    {
        await _context.Orders.AddAsync(order, cancellationToken);
    }

    public async Task AddNotificationAsync(
        Notification notification,
        CancellationToken cancellationToken)
    {
        await _context.Notifications.AddAsync(
            notification,
            cancellationToken);
    }

    public async Task<List<Order>> GetRecentOrdersAsync(
        int customerId,
        int count,
        CancellationToken cancellationToken)
    {
        return await _context.Orders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.OrderDate)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetOrderCountAsync(
        int customerId,
        CancellationToken cancellationToken)
    {
        return await _context.Orders
            .CountAsync(
                o => o.CustomerId == customerId,
                cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task BeginTransactionAsync(
        CancellationToken cancellationToken)
    {
        _transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken);
    }

    public async Task CommitTransactionAsync(
        CancellationToken cancellationToken)
    {
        if (_transaction == null)
            throw new InvalidOperationException(
                "No active transaction.");

        await _transaction.CommitAsync(cancellationToken);

        await _transaction.DisposeAsync();
        _transaction = null;
    }

    public async Task RollbackTransactionAsync(
        CancellationToken cancellationToken)
    {
        if (_transaction == null)
            return;

        await _transaction.RollbackAsync(cancellationToken);

        await _transaction.DisposeAsync();
        _transaction = null;
    }
}
