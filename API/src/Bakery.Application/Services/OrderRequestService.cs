using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Bakery.Application.Services;

public interface IOrderRequestService
{
    Task<OrderRequestDto> SubmitAsync(Guid customerId, int orderId, OrderRequestType type, SubmitOrderRequestRequest request, CancellationToken ct);
    Task<IReadOnlyList<OrderRequestDto>> ListForCustomerAsync(Guid customerId, int orderId, CancellationToken ct);
    Task<IReadOnlyList<OrderRequestDto>> ListForAdminAsync(int orderId, CancellationToken ct);
    Task<OrderRequestDto> DecideAsync(int orderId, int requestId, DecideOrderRequestRequest request, string decidedBy, CancellationToken ct);
}

public sealed class OrderRequestService : IOrderRequestService
{
    private readonly IOrderRepository _orders;
    private readonly IOrderRequestRepository _requests;
    private readonly OrderStatusProcessor _statusProcessor;
    private readonly IEmailNotificationService _notifications;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;
    private readonly ILogger<OrderRequestService> _logger;

    public OrderRequestService(
        IOrderRepository orders,
        IOrderRequestRepository requests,
        OrderStatusProcessor statusProcessor,
        IEmailNotificationService notifications,
        IUnitOfWork uow,
        TimeProvider clock,
        ILogger<OrderRequestService> logger)
    {
        _orders = orders;
        _requests = requests;
        _statusProcessor = statusProcessor;
        _notifications = notifications;
        _uow = uow;
        _clock = clock;
        _logger = logger;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task<OrderRequestDto> SubmitAsync(
        Guid customerId, int orderId, OrderRequestType type, SubmitOrderRequestRequest request, CancellationToken ct)
    {
        if (type == OrderRequestType.Modification && string.IsNullOrWhiteSpace(request.RequestedChanges))
        {
            throw new RequestValidationException(nameof(request.RequestedChanges), "Describe the changes you would like.");
        }

        var (order, saved) = await _uow.ExecuteInTransactionAsync(async token =>
        {
            // Ownership check: an order that belongs to someone else does not exist for this caller.
            var existing = await _orders.GetOwnedAsync(orderId, customerId, token) ?? throw new NotFoundException("Order not found.");
            if (!existing.IsModifiable)
            {
                throw new BusinessRuleException($"A {existing.OrderStatus} order cannot be {(type == OrderRequestType.Cancellation ? "cancelled" : "modified")}.");
            }

            if (await _requests.HasPendingAsync(existing.Id, type, token))
            {
                throw new ConflictException($"A {type.ToString().ToLowerInvariant()} request is already waiting for the bakery's decision on this order.");
            }

            var created = OrderChangeRequest.Create(existing.Id, customerId, type, request.Reason, request.RequestedChanges, Now);
            _requests.Add(created);
            await _uow.SaveChangesAsync(token);

            await _notifications.QueueOrderRequestSubmittedAsync(existing, created, token);
            await _uow.SaveChangesAsync(token);
            return (existing, created);
        }, ct);

        _logger.LogInformation("Customer {CustomerId} submitted {Type} request {RequestId} for order {OrderNumber}",
            customerId, type, saved.Id, order.OrderNumber);
        return Map(saved, order.OrderNumber);
    }

    public async Task<IReadOnlyList<OrderRequestDto>> ListForCustomerAsync(Guid customerId, int orderId, CancellationToken ct)
    {
        var order = await _orders.GetOwnedAsync(orderId, customerId, ct) ?? throw new NotFoundException("Order not found.");
        return (await _requests.ListForOrderAsync(orderId, ct)).Select(r => Map(r, order.OrderNumber)).ToList();
    }

    public async Task<IReadOnlyList<OrderRequestDto>> ListForAdminAsync(int orderId, CancellationToken ct)
    {
        var order = await _orders.GetByIdAsync(orderId, track: false, ct) ?? throw new NotFoundException("Order not found.");
        return (await _requests.ListForOrderAsync(orderId, ct)).Select(r => Map(r, order.OrderNumber)).ToList();
    }

    public async Task<OrderRequestDto> DecideAsync(
        int orderId, int requestId, DecideOrderRequestRequest request, string decidedBy, CancellationToken ct)
    {
        var approve = request.Decision == OrderRequestStatus.Approved;

        var (order, decided) = await _uow.ExecuteInTransactionAsync(async token =>
        {
            var existing = await _orders.GetByIdAsync(orderId, track: true, token) ?? throw new NotFoundException("Order not found.");
            var pending = await _requests.GetAsync(orderId, requestId, track: true, token) ?? throw new NotFoundException("Request not found.");

            // A decision is final; a repeated call must not send a second email or cancel twice.
            if (pending.Status != OrderRequestStatus.Pending)
            {
                throw new ConflictException("This request has already been decided.");
            }

            if (approve)
            {
                if (!existing.IsModifiable)
                {
                    throw new BusinessRuleException($"The order is already {existing.OrderStatus}; reject the request instead.");
                }

                if (pending.Type == OrderRequestType.Cancellation)
                {
                    // The decision email covers the cancellation, so the generic status email is suppressed.
                    await _statusProcessor.ApplyAsync(
                        existing, OrderStatus.Cancelled, decidedBy,
                        $"Cancellation request #{pending.Id} approved{(string.IsNullOrWhiteSpace(request.Remarks) ? string.Empty : ": " + request.Remarks.Trim())}",
                        notifyCustomer: false, token);
                }
            }

            pending.Decide(approve, decidedBy, request.Remarks, Now);
            await _notifications.QueueOrderRequestDecisionAsync(existing, pending, token);
            await _uow.SaveChangesAsync(token);
            return (existing, pending);
        }, ct);

        _logger.LogInformation("Request {RequestId} for order {OrderNumber} {Decision} by admin", requestId, order.OrderNumber, decided.Status);
        return Map(decided, order.OrderNumber);
    }

    private static OrderRequestDto Map(OrderChangeRequest r, string orderNumber) =>
        new(r.Id, r.OrderId, orderNumber, r.Type, r.Status, r.Reason, r.RequestedChanges, r.CreatedAt, r.DecidedAt, r.AdminRemarks);
}

public interface IEmailHistoryService
{
    Task<PagedResult<EmailNotificationDto>> ListAsync(int? orderId, EmailStatus? status, int page, int pageSize, CancellationToken ct);
}

/// <summary>Admin-only view of the email delivery log. Bodies are never returned.</summary>
public sealed class EmailHistoryService : IEmailHistoryService
{
    private readonly IEmailNotificationRepository _queue;

    public EmailHistoryService(IEmailNotificationRepository queue) => _queue = queue;

    public async Task<PagedResult<EmailNotificationDto>> ListAsync(int? orderId, EmailStatus? status, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var result = await _queue.ListAsync(new EmailNotificationQuery(orderId, status, p, size), ct);
        return new PagedResult<EmailNotificationDto>(
            result.Items.Select(n => new EmailNotificationDto(
                n.Id, n.OrderId, n.RecipientEmail, n.RecipientType, n.NotificationType, n.Subject, n.Status,
                n.AttemptCount, n.CreatedAt, n.SentAt, n.ErrorMessage)).ToList(),
            result.Page, result.PageSize, result.TotalCount);
    }
}
