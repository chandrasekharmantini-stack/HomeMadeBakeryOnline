using Bakery.API.Extensions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Services;
using Bakery.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.API.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize(Roles = Roles.Customer)]
[Produces("application/json")]
public sealed class OrdersController : ControllerBase
{
    private readonly IOrderService _orders;

    public OrdersController(IOrderService orders) => _orders = orders;

    /// <summary>Places an order from the customer's cart. Prices, totals and stock are all verified server-side.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<OrderDto>> Place([FromBody] PlaceOrderRequest request, CancellationToken ct)
    {
        var order = await _orders.PlaceOrderAsync(User.GetUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
    }

    /// <summary>Order history of the signed-in customer, newest first.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _orders.ListForCustomerAsync(User.GetUserId(), page, pageSize, ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> Get(int id, CancellationToken ct) =>
        Ok(await _orders.GetForCustomerAsync(User.GetUserId(), id, ct));
}

[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
[Produces("application/json")]
public sealed class AdminController : ControllerBase
{
    private readonly IOrderService _orders;
    private readonly IDashboardService _dashboard;

    public AdminController(IOrderService orders, IDashboardService dashboard)
    {
        _orders = orders;
        _dashboard = dashboard;
    }

    [HttpGet("orders")]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> ListOrders(
        [FromQuery] OrderStatus? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _orders.ListAllAsync(status, from?.ToUniversalTime(), to?.ToUniversalTime(), search, page, pageSize, ct));

    [HttpGet("orders/{id:int}")]
    public async Task<ActionResult<OrderDto>> GetOrder(int id, CancellationToken ct) =>
        Ok(await _orders.GetAsync(id, ct));

    /// <summary>Moves an order along Pending → Confirmed → Preparing → Ready → OutForDelivery → Delivered (or Cancelled).</summary>
    [HttpPatch("orders/{id:int}/status")]
    public async Task<ActionResult<OrderDto>> UpdateStatus(int id, [FromBody] UpdateOrderStatusRequest request, CancellationToken ct) =>
        Ok(await _orders.UpdateStatusAsync(id, request.Status, ct));

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken ct) =>
        Ok(await _dashboard.GetAsync(ct));
}
