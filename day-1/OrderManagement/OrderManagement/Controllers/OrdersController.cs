
using Microsoft.AspNetCore.Mvc;
using OrderManagement.DTOs;
using OrderManagement.Services;

namespace OrderManagement.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    [HttpPost]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<OrderResponse>> CreateOrder(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.CreateOrderAsync(
            request,
            cancellationToken);

        return CreatedAtAction(
            nameof(GetOrder),
            new { id = result.OrderId },
            result
        );
    }

    // Temporary placeholder until GET functionality is implemented.

    [HttpGet("{id:int}")]
    public IActionResult GetOrder(int id)
    {
        return Ok(new
        {
            message = "Order retrieval will be implemented later.",
            orderId = id
        });
    }
}
