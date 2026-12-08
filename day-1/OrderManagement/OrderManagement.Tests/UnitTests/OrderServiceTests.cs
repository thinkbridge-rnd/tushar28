
using Microsoft.Extensions.Logging;
using Moq;
using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Repositories;
using OrderManagement.Services;
using Xunit;

namespace OrderManagement.Tests.UnitTests;

public class OrderServiceTests
{
    private readonly Mock<IOrderRepository> _repositoryMock;
    private readonly Mock<ILogger<OrderService>> _loggerMock;
    private readonly OrderService _orderService;

    public OrderServiceTests()
    {
        _repositoryMock = new Mock<IOrderRepository>();
        _loggerMock = new Mock<ILogger<OrderService>>();

        _orderService = new OrderService(
            _repositoryMock.Object,
            _loggerMock.Object);
    }

    private void SetupCustomer(Customer customer)
    {
        _repositoryMock
            .Setup(x => x.GetCustomerByIdAsync(
                customer.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
    }

    private void SetupProducts(params Product[] products)
    {
        _repositoryMock
            .Setup(x => x.GetProductsByIdsAsync(
                It.IsAny<List<int>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(products.ToList());
    }

    private void SetupOrderHistory()
    {
        _repositoryMock
            .Setup(x => x.GetRecentOrdersAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Order>());

        _repositoryMock
            .Setup(x => x.GetOrderCountAsync(
                It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
    }

    private Customer CreateCustomer(bool isPremium = false)
    {
        return new Customer
        {
            Id = 1,
            Name = "Rahul Sharma",
            Email = "rahul@gmail.com",
            IsActive = true,
            IsPremium = isPremium,
            CreditLimit = 100000,
            AllowOverLimit = false,
            OutstandingBalance = 0
        };
    }

    private CreateOrderRequest CreateRequest(
        int productId,
        int quantity,
        string paymentMethod = "Card")
    {
        return new CreateOrderRequest
        {
            CustomerId = 1,
            ShippingAddress = "Pune, Maharashtra",
            PaymentMethod = paymentMethod,
            OrderItems = new List<CreateOrderItemRequest>
            {
                new()
                {
                    ProductId = productId,
                    Quantity = quantity
                }
            }
        };
    }

    // TEST 1:
    // Valid order should calculate the correct total.

    [Fact]
    public async Task CreateOrder_ValidRequest_ReturnsCorrectTotal()
    {
        // Arrange

        var customer = CreateCustomer();

        var product = new Product
        {
            Id = 1,
            Name = "T-Shirt",
            Category = "Clothing",
            Price = 100,
            StockQuantity = 20,
            IsAvailable = true
        };

        SetupCustomer(customer);
        SetupProducts(product);
        SetupOrderHistory();

        var request = CreateRequest(1, 2, "Card");

        // Act

        var result = await _orderService.CreateOrderAsync(
            request,
            CancellationToken.None);

        // Assert

        Assert.Equal(200m, result.SubTotal);
        Assert.Equal(0m, result.Discount);
        Assert.Equal(10m, result.Tax);
        Assert.Equal(30m, result.Shipping);
        Assert.Equal(240m, result.Total);

        Assert.Equal(2, result.TotalQuantity);

        Assert.Equal(18, product.StockQuantity);

        _repositoryMock.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // TEST 2:
    // Order should fail when requested quantity
    // exceeds available stock.

    [Fact]
    public async Task CreateOrder_InsufficientStock_ThrowsException()
    {
        // Arrange

        var customer = CreateCustomer();

        var product = new Product
        {
            Id = 1,
            Name = "Laptop",
            Category = "Electronics",
            Price = 50000,
            StockQuantity = 3,
            IsAvailable = true
        };

        SetupCustomer(customer);
        SetupProducts(product);

        var request = CreateRequest(1, 5);

        // Act

        var exception = await Assert.ThrowsAsync<OrderValidationException>(
            async () => await _orderService.CreateOrderAsync(
                request,
                CancellationToken.None));

        // Assert

        Assert.Contains("Insufficient stock", exception.Message);

        Assert.Equal(3, product.StockQuantity);

        _repositoryMock.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);

        _repositoryMock.Verify(
            x => x.RollbackTransactionAsync(
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // TEST 3:
    // Premium customer should receive 10% discount
    // on the entire line subtotal.

    [Fact]
    public async Task CreateOrder_PremiumCustomer_CalculatesCorrectDiscount()
    {
        // Arrange

        var customer = CreateCustomer(isPremium: true);

        var product = new Product
        {
            Id = 2,
            Name = "Headphones",
            Category = "Electronics",
            Price = 100,
            StockQuantity = 20,
            IsAvailable = true
        };

        SetupCustomer(customer);
        SetupProducts(product);
        SetupOrderHistory();

        var request = CreateRequest(2, 5, "Cash");

        // Act

        var result = await _orderService.CreateOrderAsync(
            request,
            CancellationToken.None);

        // Assert

        Assert.Equal(500m, result.SubTotal);

        // 10% of 500 = 50
        Assert.Equal(50m, result.Discount);

        // 18% tax on 500 = 90
        Assert.Equal(90m, result.Tax);

        Assert.Equal(50m, result.Shipping);

        // 500 - 50 + 90 + 50 = 590
        Assert.Equal(590m, result.Total);

        Assert.Equal(15, product.StockQuantity);
    }
}
