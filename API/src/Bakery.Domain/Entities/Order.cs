using Bakery.Domain.Common;
using Bakery.Domain.Enums;

namespace Bakery.Domain.Entities;

public class Order
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
    {
        [OrderStatus.Pending] = new[] { OrderStatus.Confirmed, OrderStatus.Cancelled },
        [OrderStatus.Confirmed] = new[] { OrderStatus.Preparing, OrderStatus.Cancelled },
        [OrderStatus.Preparing] = new[] { OrderStatus.Ready, OrderStatus.Cancelled },
        [OrderStatus.Ready] = new[] { OrderStatus.OutForDelivery, OrderStatus.Cancelled },
        [OrderStatus.OutForDelivery] = new[] { OrderStatus.Delivered, OrderStatus.Cancelled },
        [OrderStatus.Delivered] = Array.Empty<OrderStatus>(),
        [OrderStatus.Cancelled] = Array.Empty<OrderStatus>()
    };

    private Order()
    {
    }

    public int Id { get; private set; }
    public string OrderNumber { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public string CustomerNameSnapshot { get; private set; } = string.Empty;
    public string CustomerEmailSnapshot { get; private set; } = string.Empty;
    public string CustomerMobileSnapshot { get; private set; } = string.Empty;
    public DateTime OrderDate { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public string DeliveryAddressSnapshot { get; private set; } = string.Empty;
    public decimal SubTotal { get; private set; }
    public decimal DeliveryCharge { get; private set; }
    public decimal TotalAmount { get; private set; }
    public OrderStatus OrderStatus { get; private set; }
    public PaymentMethod PaymentMethod { get; private set; }
    public PaymentStatus PaymentStatus { get; private set; }

    /// <summary>Optimistic concurrency token: prevents two admins applying conflicting status changes (and double restock).</summary>
    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public List<OrderItem> Items { get; private set; } = new();
    public List<OrderStatusHistory> StatusHistory { get; private set; } = new();

    /// <summary>Delivered and cancelled orders are final and can no longer be edited.</summary>
    public bool IsModifiable => OrderStatus is not (OrderStatus.Delivered or OrderStatus.Cancelled);

    public static Order Create(
        string orderNumber,
        Guid customerId,
        string customerName,
        string customerEmail,
        string customerMobile,
        AddressSnapshot address,
        decimal deliveryCharge,
        PaymentMethod paymentMethod,
        DateTime utcNow)
    {
        if (deliveryCharge < 0) throw new DomainException("Delivery charge cannot be negative.");

        var order = new Order
        {
            OrderNumber = orderNumber,
            CustomerId = customerId,
            CustomerNameSnapshot = customerName,
            CustomerEmailSnapshot = customerEmail,
            CustomerMobileSnapshot = customerMobile,
            DeliveryAddressSnapshot = address.Serialize(),
            DeliveryCharge = deliveryCharge,
            PaymentMethod = paymentMethod,
            PaymentStatus = PaymentStatus.Pending,
            OrderStatus = OrderStatus.Pending,
            OrderDate = utcNow,
            UpdatedAt = utcNow
        };
        order.StatusHistory.Add(OrderStatusHistory.Record(null, OrderStatus.Pending, customerEmail, "Order placed", utcNow));
        return order;
    }

    public OrderItem AddItem(
        int productId,
        string productName,
        decimal unitPrice,
        int quantity,
        string ingredientsSnapshot,
        string customisationDetails,
        string? specialInstructions)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be greater than zero.");

        var item = new OrderItem
        {
            ProductId = productId,
            ProductNameSnapshot = productName,
            UnitPriceSnapshot = unitPrice,
            Quantity = quantity,
            LineTotal = decimal.Round(unitPrice * quantity, 2, MidpointRounding.AwayFromZero),
            IngredientsSnapshot = ingredientsSnapshot,
            CustomisationDetails = customisationDetails,
            SpecialInstructions = specialInstructions
        };
        Items.Add(item);
        RecalculateTotals();
        return item;
    }

    public void RemoveItem(OrderItem item)
    {
        EnsureModifiable();
        if (!Items.Remove(item)) throw new DomainException("Order item does not belong to this order.");
        if (Items.Count == 0) throw new DomainException("An order must keep at least one item. Cancel the order instead.");
        RecalculateTotals();
    }

    public void ChangeItemQuantity(OrderItem item, int quantity)
    {
        EnsureModifiable();
        if (quantity <= 0) throw new DomainException("Quantity must be greater than zero.");
        item.Quantity = quantity;
        item.LineTotal = decimal.Round(item.UnitPriceSnapshot * quantity, 2, MidpointRounding.AwayFromZero);
        RecalculateTotals();
    }

    public void ChangeDeliveryCharge(decimal deliveryCharge)
    {
        EnsureModifiable();
        if (deliveryCharge < 0) throw new DomainException("Delivery charge cannot be negative.");
        DeliveryCharge = decimal.Round(deliveryCharge, 2, MidpointRounding.AwayFromZero);
        RecalculateTotals();
    }

    public void ChangeDeliveryAddress(AddressSnapshot address)
    {
        EnsureModifiable();
        DeliveryAddressSnapshot = address.Serialize();
    }

    /// <summary>Stamps an admin edit: refreshes the concurrency token and records it in the audit trail.</summary>
    public void RecordModification(string changedBy, string? remarks, DateTime utcNow)
    {
        UpdatedAt = utcNow;
        ConcurrencyStamp = Guid.NewGuid();
        StatusHistory.Add(OrderStatusHistory.Record(OrderStatus, OrderStatus, changedBy, remarks, utcNow));
    }

    private void RecalculateTotals()
    {
        SubTotal = Items.Sum(i => i.LineTotal);
        TotalAmount = SubTotal + DeliveryCharge;
    }

    private void EnsureModifiable()
    {
        if (!IsModifiable) throw new DomainException($"A {OrderStatus} order cannot be modified.");
    }

    public static bool CanTransition(OrderStatus from, OrderStatus to) =>
        AllowedTransitions.TryGetValue(from, out var allowed) && allowed.Contains(to);

    public IReadOnlyList<OrderStatus> NextAllowedStatuses => AllowedTransitions[OrderStatus];

    /// <summary>Moves the order to a new status. Returns true when stock must be returned to inventory.</summary>
    public bool ChangeStatus(OrderStatus newStatus, DateTime utcNow, string changedBy = "System", string? remarks = null)
    {
        if (!CanTransition(OrderStatus, newStatus))
        {
            throw new DomainException($"Order cannot move from {OrderStatus} to {newStatus}.");
        }

        StatusHistory.Add(OrderStatusHistory.Record(OrderStatus, newStatus, changedBy, remarks, utcNow));
        OrderStatus = newStatus;
        UpdatedAt = utcNow;
        ConcurrencyStamp = Guid.NewGuid();

        switch (newStatus)
        {
            case OrderStatus.Delivered when PaymentMethod == PaymentMethod.CashOnDelivery:
                PaymentStatus = PaymentStatus.Paid;
                break;
            case OrderStatus.Cancelled:
                PaymentStatus = PaymentStatus == PaymentStatus.Paid ? PaymentStatus.Refunded : PaymentStatus.Cancelled;
                return true;
        }

        return false;
    }
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public string ProductNameSnapshot { get; set; } = string.Empty;
    public decimal UnitPriceSnapshot { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
    public string IngredientsSnapshot { get; set; } = string.Empty;

    /// <summary>JSON array of {group, option} pairs chosen at order time.</summary>
    public string CustomisationDetails { get; set; } = "[]";
    public string? SpecialInstructions { get; set; }
}
