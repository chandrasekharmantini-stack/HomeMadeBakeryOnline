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

public enum OutboxMessageType
{
    OrderPlacedAdminNotification = 0,
    OrderConfirmationCustomer = 1,
    PasswordReset = 2
}
