
using OrderManagement.Models;

namespace OrderManagement.Repositories;

public interface IOrderRepository
{
    Task<Customer?> GetCustomerByIdAsync(
        int customerId,
        CancellationToken cancellationToken);

    Task<List<Product>> GetProductsByIdsAsync(
        List<int> productIds,
        CancellationToken cancellationToken);

    Task AddOrderAsync(
        Order order,
        CancellationToken cancellationToken);

    Task AddNotificationAsync(
        Notification notification,
        CancellationToken cancellationToken);

    Task<List<Order>> GetRecentOrdersAsync(
        int customerId,
        int count,
        CancellationToken cancellationToken);

    Task<int> GetOrderCountAsync(
        int customerId,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(
        CancellationToken cancellationToken);

    Task BeginTransactionAsync(
        CancellationToken cancellationToken);

    Task CommitTransactionAsync(
        CancellationToken cancellationToken);

    Task RollbackTransactionAsync(
        CancellationToken cancellationToken);
}
