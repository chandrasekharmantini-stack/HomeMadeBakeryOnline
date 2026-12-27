using Bakery.Application.Abstractions;
using Bakery.Application.Options;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Application.Services;

public interface INotificationService
{
    /// <summary>Queues the admin and customer order emails. Does not save: the caller commits them with the order.</summary>
    Task QueueOrderPlacedAsync(Order order, CancellationToken ct);

    /// <summary>Queues a password reset email and saves.</summary>
    Task QueuePasswordResetAsync(UserInfo user, string token, CancellationToken ct);
}

public sealed class NotificationService : INotificationService
{
    private readonly IOutboxRepository _outbox;
    private readonly IUnitOfWork _uow;
    private readonly NotificationOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(
        IOutboxRepository outbox, IUnitOfWork uow, IOptions<NotificationOptions> options, TimeProvider clock, ILogger<NotificationService> logger)
    {
        _logger = logger;
        _outbox = outbox;
        _uow = uow;
        _options = options.Value;
        _clock = clock;
    }

    public async Task QueueOrderPlacedAsync(Order order, CancellationToken ct)
    {
        var now = _clock.GetUtcNow().UtcDateTime;

        if (!string.IsNullOrWhiteSpace(_options.AdminEmail))
        {
            var admin = EmailTemplates.OrderForAdmin(order, _options.BusinessName);
            await _outbox.EnqueueAsync(OutboxMessage.Create(
                OutboxMessageType.OrderPlacedAdminNotification, _options.AdminEmail, admin.Subject, admin.HtmlBody,
                $"order:{order.OrderNumber}:admin", now), ct);
        }

        else
        {
            _logger.LogWarning("Notifications:AdminEmail is not configured; admin notification for {OrderNumber} was not queued", order.OrderNumber);
        }

        var customer = EmailTemplates.OrderForCustomer(order, _options.BusinessName);
        await _outbox.EnqueueAsync(OutboxMessage.Create(
            OutboxMessageType.OrderConfirmationCustomer, order.CustomerEmailSnapshot, customer.Subject, customer.HtmlBody,
            $"order:{order.OrderNumber}:customer", now), ct);
    }

    public async Task QueuePasswordResetAsync(UserInfo user, string token, CancellationToken ct)
    {
        var link = $"{_options.FrontendBaseUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(token)}";
        var content = EmailTemplates.PasswordReset(user.FullName, link, _options.BusinessName);
        var now = _clock.GetUtcNow().UtcDateTime;

        await _outbox.EnqueueAsync(OutboxMessage.Create(
            OutboxMessageType.PasswordReset, user.Email, content.Subject, content.HtmlBody,
            $"pwdreset:{user.Id}:{Guid.NewGuid():N}", now), ct);
        await _uow.SaveChangesAsync(ct);
    }
}
