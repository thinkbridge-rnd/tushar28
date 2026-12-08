
using OrderManagement.DTOs;

namespace OrderManagement.Services;

public interface IOrderService
{
    Task<OrderResponse> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken);
}
