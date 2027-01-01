using Bakery.API.Extensions;
using Bakery.Application.Abstractions;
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
    private readonly IOrderRequestService _requests;

    public OrdersController(IOrderService orders, IOrderRequestService requests)
    {
        _orders = orders;
        _requests = requests;
    }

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
    [HttpGet("my-orders")]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _orders.ListForCustomerAsync(User.GetUserId(), page, pageSize, ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> Get(int id, CancellationToken ct) =>
        Ok(await _orders.GetForCustomerAsync(User.GetUserId(), id, ct));

    /// <summary>Asks the bakery to cancel an order. The order is NOT cancelled until the admin approves.</summary>
    [HttpPost("{id:int}/cancellation-request")]
    [ProducesResponseType(typeof(OrderRequestDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderRequestDto>> RequestCancellation(int id, [FromBody] SubmitOrderRequestRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            await _requests.SubmitAsync(User.GetUserId(), id, OrderRequestType.Cancellation, request, ct));

    /// <summary>Asks the bakery to change an order. Nothing changes until the admin acts on the request.</summary>
    [HttpPost("{id:int}/modification-request")]
    [ProducesResponseType(typeof(OrderRequestDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderRequestDto>> RequestModification(int id, [FromBody] SubmitOrderRequestRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            await _requests.SubmitAsync(User.GetUserId(), id, OrderRequestType.Modification, request, ct));

    /// <summary>The signed-in customer's cancellation and modification requests for one of their orders.</summary>
    [HttpGet("{id:int}/requests")]
    public async Task<ActionResult<IReadOnlyList<OrderRequestDto>>> ListRequests(int id, CancellationToken ct) =>
        Ok(await _requests.ListForCustomerAsync(User.GetUserId(), id, ct));
}

[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
[Produces("application/json")]
public sealed class AdminController : ControllerBase
{
    private readonly IOrderService _orders;
    private readonly IOrderRequestService _requests;
    private readonly IEmailHistoryService _emailHistory;
    private readonly IDashboardService _dashboard;
    private readonly IAdminConfigurationService _adminConfiguration;

    public AdminController(
        IOrderService orders, IOrderRequestService requests, IEmailHistoryService emailHistory,
        IDashboardService dashboard, IAdminConfigurationService adminConfiguration)
    {
        _orders = orders;
        _requests = requests;
        _emailHistory = emailHistory;
        _dashboard = dashboard;
        _adminConfiguration = adminConfiguration;
    }

    [HttpGet("settings/admin-email")]
    public async Task<ActionResult<AdminEmailDto>> GetAdminEmail(CancellationToken ct)
    {
        var email = await _adminConfiguration.GetAdminEmailAsync(ct);
        if (string.IsNullOrWhiteSpace(email))
        {
            return NotFound();
        }

        return Ok(new AdminEmailDto(email));
    }

    /// <summary>Transfers administrator access to an existing customer account; registration never grants the role.</summary>
    [HttpPut("settings/admin-email")]
    public async Task<ActionResult<AdminEmailDto>> UpdateAdminEmail(
        [FromBody] UpdateAdminEmailRequest request, CancellationToken ct)
    {
        await _adminConfiguration.ChangeAdminEmailAsync(request.Email, ct);
        var email = await _adminConfiguration.GetAdminEmailAsync(ct);
        return Ok(new AdminEmailDto(email ?? request.Email));
    }

    [HttpGet("orders")]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> ListOrders(
        [FromQuery] OrderStatus? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _orders.ListAllAsync(status, from?.ToUniversalTime(), to?.ToUniversalTime(), search, page, pageSize, ct));

    [HttpGet("orders/{id:int}")]
    public async Task<ActionResult<OrderDto>> GetOrder(int id, CancellationToken ct) =>
        Ok(await _orders.GetAsync(id, ct));

    /// <summary>
    /// Moves an order along Pending → Confirmed → Preparing → Ready → OutForDelivery → Delivered (or Cancelled)
    /// and emails the customer. PATCH is kept for existing clients.
    /// </summary>
    [HttpPut("orders/{id:int}/status")]
    [HttpPatch("orders/{id:int}/status")]
    public async Task<ActionResult<OrderDto>> UpdateStatus(int id, [FromBody] UpdateOrderStatusRequest request, CancellationToken ct) =>
        Ok(await _orders.UpdateStatusAsync(id, request.Status, request.Remarks, User.GetEmail(), ct));

    /// <summary>Edits items, delivery address or delivery charge of an open order and emails the customer the changes.</summary>
    [HttpPut("orders/{id:int}")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<OrderDto>> UpdateOrder(int id, [FromBody] UpdateOrderRequest request, CancellationToken ct) =>
        Ok(await _orders.UpdateAsync(id, request, User.GetEmail(), ct));

    /// <summary>Audit trail of an order: creation, status changes and admin edits.</summary>
    [HttpGet("orders/{id:int}/history")]
    public async Task<ActionResult<IReadOnlyList<OrderStatusHistoryDto>>> GetHistory(int id, CancellationToken ct) =>
        Ok(await _orders.GetHistoryAsync(id, ct));

    /// <summary>Customer cancellation/modification requests for an order.</summary>
    [HttpGet("orders/{id:int}/requests")]
    public async Task<ActionResult<IReadOnlyList<OrderRequestDto>>> ListRequests(int id, CancellationToken ct) =>
        Ok(await _requests.ListForAdminAsync(id, ct));

    /// <summary>Approves or rejects a customer request and emails the customer the decision. Approving a cancellation cancels the order.</summary>
    [HttpPut("orders/{id:int}/requests/{requestId:int}")]
    [ProducesResponseType(typeof(OrderRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderRequestDto>> DecideRequest(
        int id, int requestId, [FromBody] DecideOrderRequestRequest request, CancellationToken ct) =>
        Ok(await _requests.DecideAsync(id, requestId, request, User.GetEmail(), ct));

    /// <summary>Email delivery log (status, attempts, errors). Message bodies are never returned.</summary>
    [HttpGet("email-notifications")]
    public async Task<ActionResult<PagedResult<EmailNotificationDto>>> ListEmailNotifications(
        [FromQuery] int? orderId, [FromQuery] EmailStatus? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _emailHistory.ListAsync(orderId, status, page, pageSize, ct));

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken ct) =>
        Ok(await _dashboard.GetAsync(ct));
}
