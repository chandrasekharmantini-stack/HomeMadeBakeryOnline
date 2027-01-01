using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Application.Services;

/// <summary>
/// Turns business events into queued emails. Queue methods do NOT save (except <see cref="QueuePasswordResetAsync"/>):
/// the caller commits them in the same transaction as the change, so an email exists if and only if the change was saved.
/// </summary>
public interface IEmailNotificationService
{
    /// <summary>Queues the admin notification and the customer confirmation for a newly placed (already saved) order.</summary>
    Task QueueOrderPlacedAsync(Order order, IReadOnlyCollection<Product> products, CancellationToken ct);
    Task QueueCustomerRegisteredAsync(UserInfo customer, CancellationToken ct);
    Task QueueCustomerEnquiryAsync(CustomerEnquiryRequest enquiry, CancellationToken ct);

    Task QueueOrderStatusChangedAsync(Order order, OrderStatusChange change, CancellationToken ct);
    Task QueueOrderModifiedAsync(Order order, OrderSnapshot before, string? reason, DateTime modifiedAtUtc, CancellationToken ct);
    Task QueueOrderRequestSubmittedAsync(Order order, OrderChangeRequest request, CancellationToken ct);
    Task QueueOrderRequestDecisionAsync(Order order, OrderChangeRequest request, CancellationToken ct);

    /// <summary>
    /// Queues one email per customer who opted in to product updates. <paramref name="changes"/> is in priority order;
    /// the first enabled change is announced.
    /// </summary>
    Task QueueProductEventAsync(
        IReadOnlyList<ProductEventKind> changes, Product product, decimal? previousPrice, int? previousQuantity, CancellationToken ct);

    /// <summary>Queues a password reset email and saves.</summary>
    Task QueuePasswordResetAsync(UserInfo user, string token, CancellationToken ct);
}

public sealed class EmailNotificationService : IEmailNotificationService
{
    private readonly IEmailNotificationRepository _queue;
    private readonly IEmailTemplateService _templates;
    private readonly IIdentityService _identity;
    private readonly IAdminConfigurationService _adminConfiguration;
    private readonly IImageStorage _storage;
    private readonly IUnitOfWork _uow;
    private readonly NotificationOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<EmailNotificationService> _logger;

    public EmailNotificationService(
        IEmailNotificationRepository queue,
        IEmailTemplateService templates,
        IIdentityService identity,
        IAdminConfigurationService adminConfiguration,
        IImageStorage storage,
        IUnitOfWork uow,
        IOptions<NotificationOptions> options,
        TimeProvider clock,
        ILogger<EmailNotificationService> logger)
    {
        _queue = queue;
        _templates = templates;
        _identity = identity;
        _adminConfiguration = adminConfiguration;
        _storage = storage;
        _uow = uow;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task QueueOrderPlacedAsync(Order order, IReadOnlyCollection<Product> products, CancellationToken ct)
    {
        var images = products
            .Select(p => (p.Id, Url: PrimaryImageUrl(p)))
            .Where(x => x.Url is not null)
            .ToDictionary(x => x.Id, x => x.Url!);

        await QueueForAdminAsync(
            EmailNotificationType.OrderPlacedAdminNotification, _templates.NewOrderForAdmin(order, images),
            $"order:{order.OrderNumber}:placed:admin", order.Id, order.OrderNumber, ct);

        await QueueAsync(
            EmailNotificationType.OrderConfirmationCustomer, EmailRecipientType.Customer, order.CustomerEmailSnapshot,
            _templates.OrderConfirmationForCustomer(order), $"order:{order.OrderNumber}:placed:customer", order.Id, ct);
    }

    public Task QueueCustomerRegisteredAsync(UserInfo customer, CancellationToken ct) =>
        QueueForAdminAsync(
            EmailNotificationType.CustomerRegisteredAdminNotification,
            _templates.CustomerRegisteredForAdmin(customer),
            $"customer:{customer.Id:N}:registered:admin", null, "customer registration", ct);

    public Task QueueCustomerEnquiryAsync(CustomerEnquiryRequest enquiry, CancellationToken ct) =>
        QueueForAdminAsync(
            EmailNotificationType.CustomerEnquiryAdminNotification,
            _templates.CustomerEnquiryForAdmin(enquiry),
            $"enquiry:{Guid.NewGuid():N}:admin", null, "customer enquiry", ct);

    public async Task QueueOrderStatusChangedAsync(Order order, OrderStatusChange change, CancellationToken ct)
    {
        var type = change.Current switch
        {
            OrderStatus.Confirmed => EmailNotificationType.OrderConfirmed,
            OrderStatus.Preparing => EmailNotificationType.OrderPreparing,
            OrderStatus.Ready => EmailNotificationType.OrderReady,
            OrderStatus.OutForDelivery => EmailNotificationType.OrderOutForDelivery,
            OrderStatus.Delivered => EmailNotificationType.OrderDelivered,
            OrderStatus.Cancelled => EmailNotificationType.OrderCancelled,
            _ => EmailNotificationType.OrderStatusChanged
        };

        await QueueAsync(
            type, EmailRecipientType.Customer, order.CustomerEmailSnapshot, _templates.ForStatusChange(order, change),
            $"order:{order.OrderNumber}:status:{change.Current}", order.Id, ct);

        if (change.Current == OrderStatus.Cancelled)
        {
            await QueueForAdminAsync(
                EmailNotificationType.OrderCancelledAdminNotification,
                _templates.OrderCancelledForAdmin(order, change),
                $"order:{order.OrderNumber}:cancelled:admin", order.Id, order.OrderNumber, ct);
        }

        if (change.PreviousPaymentStatus.HasValue &&
            change.CurrentPaymentStatus.HasValue &&
            change.PreviousPaymentStatus != change.CurrentPaymentStatus)
        {
            await QueueForAdminAsync(
                EmailNotificationType.PaymentStatusChangedAdminNotification,
                _templates.PaymentStatusChangedForAdmin(order, change),
                $"order:{order.OrderNumber}:payment:{change.CurrentPaymentStatus}:admin",
                order.Id, order.OrderNumber, ct);
        }
    }

    public Task QueueOrderModifiedAsync(Order order, OrderSnapshot before, string? reason, DateTime modifiedAtUtc, CancellationToken ct) =>
        QueueAsync(
            EmailNotificationType.OrderModified, EmailRecipientType.Customer, order.CustomerEmailSnapshot,
            _templates.OrderModified(order, before, reason, modifiedAtUtc),
            $"order:{order.OrderNumber}:modified:{order.ConcurrencyStamp:N}", order.Id, ct);

    public Task QueueOrderRequestSubmittedAsync(Order order, OrderChangeRequest request, CancellationToken ct)
    {
        var isCancellation = request.Type == OrderRequestType.Cancellation;
        return QueueForAdminAsync(
            isCancellation ? EmailNotificationType.CancellationRequestAdmin : EmailNotificationType.ModificationRequestAdmin,
            isCancellation ? _templates.CancellationRequestForAdmin(order, request) : _templates.ModificationRequestForAdmin(order, request),
            $"request:{request.Id}:submitted", order.Id, order.OrderNumber, ct);
    }

    public Task QueueOrderRequestDecisionAsync(Order order, OrderChangeRequest request, CancellationToken ct) =>
        QueueAsync(
            EmailNotificationType.RequestDecisionCustomer, EmailRecipientType.Customer, order.CustomerEmailSnapshot,
            _templates.RequestDecisionForCustomer(order, request), $"request:{request.Id}:decision", order.Id, ct);

    public async Task QueueProductEventAsync(
        IReadOnlyList<ProductEventKind> changes, Product product, decimal? previousPrice, int? previousQuantity, CancellationToken ct)
    {
        var events = _options.ProductEvents;
        if (!events.Enabled || product.IsDeleted) return;

        bool IsEnabled(ProductEventKind kind) => kind switch
        {
            ProductEventKind.Created => events.ProductCreated,
            ProductEventKind.PriceChanged => events.PriceChanged,
            ProductEventKind.AvailabilityChanged => events.AvailabilityChanged,
            _ => events.StockUpdated
        };

        // One email per edit: the first enabled change wins, so a single save never sends several emails to a customer.
        var kind = changes.Cast<ProductEventKind?>().FirstOrDefault(k => IsEnabled(k!.Value));

        // Only products customers can see are announced, except when one has just been taken off sale.
        if (kind is null || (!product.IsAvailable && kind != ProductEventKind.AvailabilityChanged)) return;

        var subscribers = await _identity.GetProductUpdateSubscribersAsync(ct);
        if (subscribers.Count == 0) return;

        var type = kind switch
        {
            ProductEventKind.Created => EmailNotificationType.ProductCreated,
            ProductEventKind.PriceChanged => EmailNotificationType.ProductPriceChanged,
            ProductEventKind.AvailabilityChanged => EmailNotificationType.ProductAvailabilityChanged,
            _ => EmailNotificationType.ProductStockUpdated
        };

        var model = new ProductEmailModel(
            kind.Value, product.Name, product.Unit, product.Price, previousPrice, product.IsAvailable,
            product.AvailableQuantity, previousQuantity, PrimaryImageUrl(product));
        var stamp = Now.Ticks;

        foreach (var subscriber in subscribers)
        {
            await QueueAsync(
                type, EmailRecipientType.Customer, subscriber.Email, _templates.ProductUpdate(model, subscriber.FullName),
                $"product:{product.Id}:{kind}:{stamp}:{subscriber.Id:N}", null, ct);
        }
    }

    public async Task QueuePasswordResetAsync(UserInfo user, string token, CancellationToken ct)
    {
        var link = $"{_options.FrontendBaseUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(token)}";
        await QueueAsync(
            EmailNotificationType.PasswordReset, EmailRecipientType.Customer, user.Email,
            _templates.PasswordReset(user.FullName, link), $"pwdreset:{user.Id}:{Guid.NewGuid():N}", null, ct);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task QueueForAdminAsync(
        EmailNotificationType type,
        EmailContent content,
        string key,
        int? orderId,
        string eventDescription,
        CancellationToken ct)
    {
        var adminEmail = await _adminConfiguration.GetAdminEmailAsync(ct);
        if (string.IsNullOrWhiteSpace(adminEmail))
        {
            _logger.LogWarning("The active admin email is not configured; {Type} for {EventDescription} was not queued",
                type, eventDescription);
            return;
        }

        await QueueAsync(type, EmailRecipientType.Admin, adminEmail, content, key, orderId, ct);
    }

    private async Task QueueAsync(
        EmailNotificationType type, EmailRecipientType recipientType, string recipient, EmailContent content,
        string key, int? orderId, CancellationToken ct)
    {
        var queued = await _queue.EnqueueAsync(
            EmailNotification.Create(type, recipientType, recipient, content.Subject, content.HtmlBody, key, orderId, Now), ct);
        if (!queued)
        {
            _logger.LogInformation("Notification {Key} was already queued; skipping duplicate", key);
        }
    }

    private string? PrimaryImageUrl(Product product)
    {
        if (string.IsNullOrWhiteSpace(_options.PublicApiBaseUrl)) return null;

        var image = product.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).FirstOrDefault();
        return image is null ? null : _options.PublicApiBaseUrl.TrimEnd('/') + _storage.GetPublicUrl(image.StoragePath);
    }
}
