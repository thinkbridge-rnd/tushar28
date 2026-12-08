
namespace OrderManagement.DTOs;

public class OrderResponse
{
    public int OrderId { get; set; }

    public string TrackingNumber { get; set; } = string.Empty;

    public string InvoiceNumber { get; set; } = string.Empty;

    public string CustomerName { get; set; } = string.Empty;

    public string? CustomerEmail { get; set; }

    public DateTime OrderDate { get; set; }

    public string Status { get; set; } = string.Empty;

    public string PaymentMethod { get; set; } = string.Empty;

    public string PaymentStatus { get; set; } = string.Empty;

    public List<OrderItemResponse> Items { get; set; } = [];

    public decimal SubTotal { get; set; }

    public decimal Discount { get; set; }

    public decimal Tax { get; set; }

    public decimal Shipping { get; set; }

    public decimal Total { get; set; }

    public int TotalQuantity { get; set; }

    public int PreviousOrderCount { get; set; }

    public List<RecentOrderResponse> RecentOrders { get; set; } = [];
}

public class OrderItemResponse
{
    public int ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal Discount { get; set; }

    public decimal Total { get; set; }
}

public class RecentOrderResponse
{
    public int Id { get; set; }

    public DateTime OrderDate { get; set; }

    public decimal Amount { get; set; }

    public string Status { get; set; } = string.Empty;
}
