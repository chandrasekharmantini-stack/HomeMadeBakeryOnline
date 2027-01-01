namespace Bakery.Domain.Enums;

public enum OrderStatus
{
    Pending = 0,
    Confirmed = 1,
    Preparing = 2,
    Ready = 3,
    OutForDelivery = 4,
    Delivered = 5,
    Cancelled = 6
}

public enum PaymentMethod
{
    CashOnDelivery = 0
}

public enum PaymentStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    Refunded = 3,
    Cancelled = 4
}

public enum AddressType
{
    Home = 0,
    Work = 1,
    Other = 2
}

public enum EmailNotificationType
{
    OrderPlacedAdminNotification = 0,
    OrderConfirmationCustomer = 1,
    PasswordReset = 2,
    OrderStatusChanged = 3,
    OrderConfirmed = 4,
    OrderPreparing = 5,
    OrderReady = 6,
    OrderOutForDelivery = 7,
    OrderDelivered = 8,
    OrderCancelled = 9,
    OrderModified = 10,
    CancellationRequestAdmin = 11,
    ModificationRequestAdmin = 12,
    RequestDecisionCustomer = 13,
    ProductCreated = 14,
    ProductPriceChanged = 15,
    ProductAvailabilityChanged = 16,
    ProductStockUpdated = 17,
    CustomerRegisteredAdminNotification = 18,
    CustomerEnquiryAdminNotification = 19,
    OrderCancelledAdminNotification = 20,
    PaymentStatusChangedAdminNotification = 21
}

public enum EmailRecipientType
{
    Admin = 0,
    Customer = 1
}

public enum EmailStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2
}

public enum OrderRequestType
{
    Cancellation = 0,
    Modification = 1
}

public enum OrderRequestStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}
