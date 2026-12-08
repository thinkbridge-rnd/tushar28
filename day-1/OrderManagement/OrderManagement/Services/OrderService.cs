
using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Repositories;

namespace OrderManagement.Services;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _repository;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        IOrderRepository repository,
        ILogger<OrderService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<OrderResponse> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        await _repository.BeginTransactionAsync(cancellationToken);

        try
        {
            // 1. Validate basic request data

            if (string.IsNullOrWhiteSpace(request.ShippingAddress))
                throw new OrderValidationException(
                    "Shipping address is required.");

            if (request.ShippingAddress.Length > 250)
                throw new OrderValidationException(
                    "Shipping address is too long.");

            if (request.OrderItems == null ||
                request.OrderItems.Count == 0)
                throw new OrderValidationException(
                    "Order must contain at least one item.");

            if (request.OrderItems.Any(item => item == null))
                throw new OrderValidationException(
                    "Order cannot contain null items.");

            if (request.OrderItems.Any(item =>
                item.ProductId <= 0 || item.Quantity <= 0))
                throw new OrderValidationException(
                    "Invalid product ID or quantity.");

            int totalQuantity = request.OrderItems.Sum(x => x.Quantity);

            if (totalQuantity > 100)
                throw new OrderValidationException(
                    "Maximum order quantity is 100.");

            // 2. Validate customer

            var customer = await _repository.GetCustomerByIdAsync(
                request.CustomerId,
                cancellationToken);

            if (customer == null)
                throw new OrderValidationException(
                    "Customer not found.");

            if (!customer.IsActive)
                throw new OrderValidationException(
                    "Customer account is inactive.");

            if (customer.CreditLimit < 0 ||
                customer.OutstandingBalance < 0)
                throw new OrderValidationException(
                    "Invalid customer credit information.");

            // 3. Validate payment method and calculate shipping

            decimal shippingCharges = request.PaymentMethod switch
            {
                "Cash" => 50m,
                "Card" => 30m,
                "UPI" => 0m,
                _ => throw new OrderValidationException(
                    "Invalid payment method.")
            };

            // 4. Fetch all requested products in one query

            var productIds = request.OrderItems
                .Select(x => x.ProductId)
                .Distinct()
                .ToList();

            var products = await _repository.GetProductsByIdsAsync(
                productIds,
                cancellationToken);

            var productLookup = products.ToDictionary(p => p.Id);

            decimal subTotal = 0;
            decimal totalDiscount = 0;
            decimal taxAmount = 0;

            var orderItems = new List<OrderItem>();

            // 5. Process each requested product


            var requestedQuantities = request.OrderItems
                .GroupBy(x => x.ProductId)
                .ToDictionary(
                    group => group.Key,
                    group => group.Sum(x => x.Quantity)
                );

            // 1. Validate all requested products and their combined stock.

            foreach (var productId in requestedQuantities.Keys)
            {
                if (!productLookup.TryGetValue(productId, out var product))
                {
                    throw new OrderValidationException(
                        $"Product {productId} not found.");
                }

                if (!product.IsAvailable)
                {
                    throw new OrderValidationException(
                        $"Product {product.Name} is unavailable.");
                }

                if (product.Price <= 0)
                {
                    throw new OrderValidationException(
                        $"Product {product.Name} has invalid price.");
                }

                int totalRequestedQuantity = requestedQuantities[productId];

                if (product.StockQuantity < totalRequestedQuantity)
                {
                    throw new OrderValidationException(
                        $"Insufficient stock for {product.Name}. " +
                        $"Available: {product.StockQuantity}, " +
                        $"Requested: {totalRequestedQuantity}.");
                }
            }

            // 2. Calculate each order item's price, discount and tax.

            foreach (var requestedItem in request.OrderItems)
            {
                var product = productLookup[requestedItem.ProductId];

                decimal discountPercentage = customer.IsPremium
                    ? 0.10m
                    : requestedItem.Quantity >= 5 ? 0.05m : 0m;

                decimal lineSubTotal =
                    product.Price * requestedItem.Quantity;

                decimal itemDiscount =
                    lineSubTotal * discountPercentage;

                decimal lineTotal = lineSubTotal - itemDiscount;

                decimal taxPercentage = product.Category.ToLowerInvariant() switch
                {
                    "electronics" => 0.18m,
                    "clothing" => 0.05m,
                    _ => 0.12m
                };

                taxAmount += lineSubTotal * taxPercentage;

                subTotal += lineSubTotal;
                totalDiscount += itemDiscount;

                orderItems.Add(new OrderItem
                {
                    ProductId = product.Id,
                    Product = product,
                    ProductName = product.Name,
                    Quantity = requestedItem.Quantity,
                    UnitPrice = product.Price,
                    Discount = itemDiscount,
                    TotalPrice = lineTotal
                });
            }

            // 3. Deduct stock once per product.

            foreach (var product in products)
            {
                product.StockQuantity -= requestedQuantities[product.Id];
            }

            // 9. Validate final order amount

            decimal payableAmount = subTotal - totalDiscount;

            if (payableAmount <= 0)
                throw new OrderValidationException(
                    "Order amount must be greater than zero.");

            if (payableAmount >= 2000)
                shippingCharges = 0;

            decimal grandTotal =
                payableAmount + taxAmount + shippingCharges;

            // Check credit against the final amount.

            if (!customer.AllowOverLimit &&
                customer.OutstandingBalance + grandTotal >
                customer.CreditLimit)
            {
                throw new OrderValidationException(
                    "Order exceeds customer's available credit limit.");
            }

            // 10. Generate order information

            DateTime now = DateTime.UtcNow;

            string trackingNumber =
                $"ORD-{Guid.NewGuid():N}";

            string invoiceNumber =
                $"INV-{Guid.NewGuid():N}";

            string paymentStatus = request.PaymentMethod switch
            {
                "UPI" => "Awaiting Payment",
                "Card" => "Payment Processing",
                _ => "Unpaid"
            };

            // 11. Create order entity

            var order = new Order
            {
                CustomerId = customer.Id,
                OrderDate = now,
                ShippingAddress = request.ShippingAddress.Trim(),
                PaymentMethod = request.PaymentMethod,
                PaymentStatus = paymentStatus,
                Status = "Pending",
                IsPaid = false,

                SubTotal = subTotal,
                DiscountAmount = totalDiscount,
                TaxAmount = taxAmount,
                ShippingCharges = shippingCharges,
                TotalAmount = grandTotal,
                TotalQuantity = totalQuantity,

                TrackingNumber = trackingNumber,
                InvoiceNumber = invoiceNumber,

                CreatedBy = "System",
                UpdatedAt = now,

                OrderItems = orderItems
            };

            // 12. Save order and notification

            await _repository.AddOrderAsync(
                order,
                cancellationToken);

            var notification = new Notification
            {
                CustomerId = customer.Id,
                Title = "Order Placed Successfully",
                Message = $"Your order {trackingNumber} has been placed.",
                CreatedAt = now,
                IsRead = false
            };

            await _repository.AddNotificationAsync(
                notification,
                cancellationToken);

            await _repository.SaveChangesAsync(cancellationToken);

            // 13. Retrieve order history

            var recentOrders = await _repository.GetRecentOrdersAsync(
                customer.Id,
                5,
                cancellationToken);

            var previousOrderCount = await _repository.GetOrderCountAsync(
                customer.Id,
                cancellationToken);

            // 14. Build strongly typed response

            var response = new OrderResponse
            {
                OrderId = order.Id,
                TrackingNumber = order.TrackingNumber,
                InvoiceNumber = order.InvoiceNumber,

                CustomerName = customer.Name,
                CustomerEmail = customer.Email,

                OrderDate = order.OrderDate,
                Status = order.Status,
                PaymentMethod = order.PaymentMethod,
                PaymentStatus = order.PaymentStatus,

                SubTotal = order.SubTotal,
                Discount = order.DiscountAmount,
                Tax = order.TaxAmount,
                Shipping = order.ShippingCharges,
                Total = order.TotalAmount,
                TotalQuantity = order.TotalQuantity,

                PreviousOrderCount = previousOrderCount,

                Items = order.OrderItems.Select(item =>
                    new OrderItemResponse
                    {
                        ProductId = item.ProductId,
                        ProductName = item.ProductName,
                        Quantity = item.Quantity,
                        UnitPrice = item.UnitPrice,
                        Discount = item.Discount,
                        Total = item.TotalPrice
                    }).ToList(),

                RecentOrders = recentOrders.Select(previous =>
                    new RecentOrderResponse
                    {
                        Id = previous.Id,
                        OrderDate = previous.OrderDate,
                        Amount = previous.TotalAmount,
                        Status = previous.Status
                    }).ToList()
            };

            // 15. Commit transaction

            await _repository.CommitTransactionAsync(
                cancellationToken);

            return response;
        }
        catch
        {
            // Roll back all changes if anything fails.
            // Use CancellationToken.None so cancellation of the
            // HTTP request doesn't prevent rollback.

            await _repository.RollbackTransactionAsync(
                CancellationToken.None);

            throw;
        }
    }
}
