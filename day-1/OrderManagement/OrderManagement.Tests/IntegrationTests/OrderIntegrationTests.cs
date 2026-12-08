
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Data;
using OrderManagement.DTOs;
using OrderManagement.Models;
using Xunit;

namespace OrderManagement.Tests.IntegrationTests;

public class OrderIntegrationTests
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public OrderIntegrationTests(
        CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreateOrder_ValidRequest_Returns201AndPersistsOrder()
    {
        // ARRANGE

        // Seed test database.

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            await context.Database.EnsureCreatedAsync();

            var customer = new Customer
            {
                Id = 1,
                Name = "Rahul Sharma",
                Email = "rahul@gmail.com",
                IsActive = true,
                IsPremium = false,
                CreditLimit = 100000,
                AllowOverLimit = false,
                OutstandingBalance = 0
            };

            var product = new Product
            {
                Id = 1,
                Name = "T-Shirt",
                Category = "Clothing",
                Price = 100,
                StockQuantity = 20,
                IsAvailable = true
            };

            context.Customers.Add(customer);
            context.Products.Add(product);

            await context.SaveChangesAsync();
        }

        var request = new CreateOrderRequest
        {
            CustomerId = 1,
            ShippingAddress = "Pune, Maharashtra",
            PaymentMethod = "Card",

            OrderItems =
            [
                new CreateOrderItemRequest
                {
                    ProductId = 1,
                    Quantity = 2
                }
            ]
        };

        // ACT

        var response = await _client.PostAsJsonAsync(
            "/api/orders",
            request);

        // ASSERT: HTTP response

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var result = await response.Content
            .ReadFromJsonAsync<OrderResponse>();

        Assert.NotNull(result);

        Assert.True(result.OrderId > 0);
        Assert.False(string.IsNullOrWhiteSpace(result.TrackingNumber));
        Assert.False(string.IsNullOrWhiteSpace(result.InvoiceNumber));

        Assert.Equal(200m, result.SubTotal);
        Assert.Equal(0m, result.Discount);
        Assert.Equal(10m, result.Tax);
        Assert.Equal(30m, result.Shipping);
        Assert.Equal(240m, result.Total);

        Assert.Single(result.Items);

        // ASSERT: Database persistence

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            var savedOrder = await context.Orders
                .Include(o => o.OrderItems)
                .FirstOrDefaultAsync(o => o.Id == result.OrderId);

            Assert.NotNull(savedOrder);

            Assert.Equal(240m, savedOrder.TotalAmount);
            Assert.Equal(2, savedOrder.TotalQuantity);

            Assert.Single(savedOrder.OrderItems);

            var savedProduct = await context.Products
                .FirstAsync(p => p.Id == 1);

            Assert.Equal(18, savedProduct.StockQuantity);

            var notification = await context.Notifications
                .FirstOrDefaultAsync(n => n.CustomerId == 1);

            Assert.NotNull(notification);
            Assert.Equal(
                "Order Placed Successfully",
                notification.Title);
        }
    }
}
