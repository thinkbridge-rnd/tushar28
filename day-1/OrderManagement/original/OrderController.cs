using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Data;
using OrderManagement.Models;

namespace OrderManagement.Legacy.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OrdersController : ControllerBase
    {
        private readonly AppDbContext _context;

        public OrdersController(AppDbContext context)
        {
            _context = context;
        }

        [HttpPost]
        public async Task<object> CreateOrder([FromBody] Order order)
        {
            try
            {
                if (order == null)
                {
                    return new
                    {
                        success = false,
                        message = "Invalid order request"
                    };
                }

                if (order.CustomerId <= 0)
                {
                    return new
                    {
                        success = false,
                        message = "Customer ID is required"
                    };
                }

                if (order.OrderItems == null || order.OrderItems.Count == 0)
                {
                    return new
                    {
                        success = false,
                        message = "Order must contain at least one item"
                    };
                }

                Customer customer = null;

                try
                {
                    customer = _context.Customers
                        .FirstOrDefault(x => x.Id == order.CustomerId);
                }
                catch
                {
                }

                if (customer == null)
                {
                    return new
                    {
                        success = false,
                        message = "Customer not found"
                    };
                }

                if (customer.IsActive == false)
                {
                    return new
                    {
                        success = false,
                        message = "Customer account is inactive"
                    };
                }

                if (customer.CreditLimit < 0)
                {
                    return new
                    {
                        success = false,
                        message = "Invalid customer credit limit"
                    };
                }

                decimal totalAmount = 0;
                decimal totalDiscount = 0;
                decimal taxAmount = 0;
                decimal shippingCharges = 0;
                int totalQuantity = 0;

                List<OrderItem> validItems = new List<OrderItem>();

                foreach (var item in order.OrderItems)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    if (item.ProductId <= 0)
                    {
                        return new
                        {
                            success = false,
                            message = "Invalid product ID"
                        };
                    }

                    if (item.Quantity <= 0)
                    {
                        return new
                        {
                            success = false,
                            message = "Quantity must be greater than zero"
                        };
                    }

                    Product product = null;

                    try
                    {
                        product = _context.Products
                            .FirstOrDefault(p => p.Id == item.ProductId);
                    }
                    catch
                    {
                    }

                    if (product == null)
                    {
                        return new
                        {
                            success = false,
                            message = "Product not found",
                            productId = item.ProductId
                        };
                    }

                    if (!product.IsAvailable)
                    {
                        return new
                        {
                            success = false,
                            message = "Product is currently unavailable",
                            productName = product.Name
                        };
                    }

                    if (product.StockQuantity < item.Quantity)
                    {
                        return new
                        {
                            success = false,
                            message = "Insufficient stock",
                            product = product.Name,
                            availableStock = product.StockQuantity,
                            requestedQuantity = item.Quantity
                        };
                    }

                    if (product.Price <= 0)
                    {
                        return new
                        {
                            success = false,
                            message = "Product has invalid price",
                            productId = product.Id
                        };
                    }

                    decimal itemPrice = product.Price;
                    decimal itemDiscount = 0;

                    if (customer.IsPremium)
                    {
                        itemDiscount = itemPrice * 0.10m;
                    }
                    else if (item.Quantity >= 5)
                    {
                        itemDiscount = itemPrice * 0.05m;
                    }

                    if (product.Category == "Electronics")
                    {
                        taxAmount += (itemPrice * item.Quantity) * 0.18m;
                    }
                    else if (product.Category == "Clothing")
                    {
                        taxAmount += (itemPrice * item.Quantity) * 0.05m;
                    }
                    else
                    {
                        taxAmount += (itemPrice * item.Quantity) * 0.12m;
                    }

                    decimal lineTotal = (itemPrice * item.Quantity) - itemDiscount;

                    totalAmount += lineTotal;
                    totalDiscount += itemDiscount;
                    totalQuantity += item.Quantity;

                    item.ProductName = product.Name;
                    item.UnitPrice = itemPrice;
                    item.Discount = itemDiscount;
                    item.TotalPrice = lineTotal;

                    validItems.Add(item);

                    product.StockQuantity -= item.Quantity;

                    try
                    {
                        _context.Products.Update(product);
                    }
                    catch
                    {
                    }
                }

                if (totalAmount <= 0)
                {
                    return new
                    {
                        success = false,
                        message = "Order amount must be greater than zero"
                    };
                }

                if (totalAmount > customer.CreditLimit && !customer.AllowOverLimit)
                {
                    return new
                    {
                        success = false,
                        message = "Order exceeds customer credit limit",
                        creditLimit = customer.CreditLimit,
                        orderAmount = totalAmount
                    };
                }

                if (totalQuantity > 100)
                {
                    return new
                    {
                        success = false,
                        message = "Maximum order quantity is 100"
                    };
                }

                if (order.ShippingAddress == null ||
                    order.ShippingAddress.Trim() == "")
                {
                    return new
                    {
                        success = false,
                        message = "Shipping address is required"
                    };
                }

                if (order.ShippingAddress.Length > 250)
                {
                    return new
                    {
                        success = false,
                        message = "Shipping address is too long"
                    };
                }

                if (order.PaymentMethod == "Cash")
                {
                    shippingCharges = 50;
                }
                else if (order.PaymentMethod == "Card")
                {
                    shippingCharges = 30;
                }
                else if (order.PaymentMethod == "UPI")
                {
                    shippingCharges = 0;
                }
                else
                {
                    return new
                    {
                        success = false,
                        message = "Invalid payment method"
                    };
                }

                if (totalAmount >= 2000)
                {
                    shippingCharges = 0;
                }

                decimal grandTotal = totalAmount + taxAmount + shippingCharges;

                if (customer.OutstandingBalance > 0)
                {
                    if (customer.OutstandingBalance + grandTotal > customer.CreditLimit)
                    {
                        return new
                        {
                            success = false,
                            message = "Customer has insufficient remaining credit",
                            outstandingBalance = customer.OutstandingBalance,
                            creditLimit = customer.CreditLimit
                        };
                    }
                }

                order.OrderItems = validItems;
                order.SubTotal = totalAmount;
                order.DiscountAmount = totalDiscount;
                order.TaxAmount = taxAmount;
                order.ShippingCharges = shippingCharges;
                order.TotalAmount = grandTotal;
                order.TotalQuantity = totalQuantity;
                order.OrderDate = DateTime.Now;
                order.Status = "Pending";
                order.IsPaid = false;
                order.PaymentStatus = "Unpaid";

                if (order.PaymentMethod == "UPI")
                {
                    order.PaymentStatus = "Awaiting Payment";
                }

                if (order.PaymentMethod == "Card")
                {
                    order.PaymentStatus = "Payment Processing";
                }

                order.TrackingNumber = "ORD-" +
                    DateTime.Now.ToString("yyyyMMdd") +
                    "-" + new Random().Next(1000, 9999);

                order.InvoiceNumber = "INV-" +
                    DateTime.Now.Year +
                    "-" + new Random().Next(10000, 99999);

                order.CreatedBy = "System";
                order.UpdatedAt = DateTime.Now;

                try
                {
                    _context.Orders.Add(order);
                }
                catch
                {
                }

                try
                {
                    _context.SaveChanges();
                }
                catch
                {
                }

                if (order.Id > 0)
                {
                    try
                    {
                        var notification = new Notification
                        {
                            CustomerId = customer.Id,
                            Title = "Order Placed Successfully",
                            Message = "Your order " + order.TrackingNumber +
                                      " has been placed.",
                            CreatedAt = DateTime.Now,
                            IsRead = false
                        };

                        _context.Notifications.Add(notification);
                        _context.SaveChanges();
                    }
                    catch
                    {
                    }
                }

                if (customer.Email != null && customer.Email != "")
                {
                    string emailMessage = "Hello " + customer.Name +
                        ", your order has been placed successfully. " +
                        "Order Number: " + order.TrackingNumber +
                        ". Total Amount: " + grandTotal;

                    // Email sending logic was added here previously.
                    Console.WriteLine(emailMessage);
                }

                var orderHistory = _context.Orders
                    .Where(x => x.CustomerId == customer.Id)
                    .OrderByDescending(x => x.OrderDate)
                    .Take(5)
                    .ToList();

                var previousOrderCount = _context.Orders
                    .Where(x => x.CustomerId == customer.Id)
                    .Count();

                var customerDetails = _context.Customers
                    .FirstOrDefault(x => x.Id == customer.Id);

                var orderResponse = new
                {
                    success = true,
                    message = "Order placed successfully",
                    data = new
                    {
                        orderId = order.Id,
                        trackingNumber = order.TrackingNumber,
                        invoiceNumber = order.InvoiceNumber,
                        customer = new
                        {
                            id = customerDetails.Id,
                            name = customerDetails.Name,
                            email = customerDetails.Email,
                            isPremium = customerDetails.IsPremium
                        },
                        orderDate = order.OrderDate,
                        status = order.Status,
                        paymentMethod = order.PaymentMethod,
                        paymentStatus = order.PaymentStatus,
                        items = order.OrderItems.Select(x => new
                        {
                            productId = x.ProductId,
                            productName = x.ProductName,
                            quantity = x.Quantity,
                            unitPrice = x.UnitPrice,
                            discount = x.Discount,
                            total = x.TotalPrice
                        }).ToList(),
                        summary = new
                        {
                            subTotal = order.SubTotal,
                            discount = order.DiscountAmount,
                            tax = order.TaxAmount,
                            shipping = order.ShippingCharges,
                            total = order.TotalAmount,
                            totalQuantity = order.TotalQuantity
                        },
                        previousOrders = previousOrderCount,
                        recentOrderHistory = orderHistory.Select(x => new
                        {
                            id = x.Id,
                            date = x.OrderDate,
                            amount = x.TotalAmount,
                            status = x.Status
                        }).ToList()
                    }
                };

                return orderResponse;
            }
            catch (Exception ex)
            {
                return new
                {
                    success = false,
                    message = "An error occurred while processing order",
                    error = ex.Message
                };
            }
        }
    }
}