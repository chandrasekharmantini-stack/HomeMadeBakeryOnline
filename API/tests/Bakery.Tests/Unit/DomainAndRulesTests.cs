using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Application.Services;
using Bakery.Domain.Common;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;

namespace Bakery.Tests.Unit;

public class OrderDomainTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly AddressSnapshot Address = new("1 Main", null, "Pune", "MH", "411001", null, "Home");

    private static Order NewOrder(decimal delivery = 40m) =>
        Order.Create("HMB-TEST", Guid.NewGuid(), "A", "a@b.com", "9876543210", Address, delivery, PaymentMethod.CashOnDelivery, Now);

    [Fact]
    public void AddItem_CalculatesLineSubtotalAndTotal()
    {
        var order = NewOrder(40m);
        order.AddItem(1, "Cookie", 33.33m, 3, "Flour", "[]", null);
        order.AddItem(2, "Cake", 100m, 1, "Flour", "[]", null);

        Assert.Equal(99.99m, order.Items[0].LineTotal);
        Assert.Equal(199.99m, order.SubTotal);
        Assert.Equal(239.99m, order.TotalAmount);
    }

    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Confirmed, true)]
    [InlineData(OrderStatus.Pending, OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Pending, OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Confirmed, OrderStatus.Pending, false)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Ready, true)]
    [InlineData(OrderStatus.Ready, OrderStatus.OutForDelivery, true)]
    [InlineData(OrderStatus.OutForDelivery, OrderStatus.Delivered, true)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Confirmed, false)]
    public void StatusTransitions_FollowTheFulfilmentFlow(OrderStatus from, OrderStatus to, bool allowed) =>
        Assert.Equal(allowed, Order.CanTransition(from, to));

    [Fact]
    public void Cancelling_RequestsRestock_AndDeliveringMarksCodAsPaid()
    {
        var cancelled = NewOrder();
        Assert.True(cancelled.ChangeStatus(OrderStatus.Cancelled, Now));
        Assert.Equal(PaymentStatus.Cancelled, cancelled.PaymentStatus);

        var delivered = NewOrder();
        foreach (var s in new[] { OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery })
            Assert.False(delivered.ChangeStatus(s, Now));
        Assert.False(delivered.ChangeStatus(OrderStatus.Delivered, Now));
        Assert.Equal(PaymentStatus.Paid, delivered.PaymentStatus);
    }

    [Fact]
    public void InvalidTransition_Throws() =>
        Assert.Throws<DomainException>(() => NewOrder().ChangeStatus(OrderStatus.Delivered, Now));

    [Fact]
    public void ChangeStatus_RotatesConcurrencyStamp()
    {
        var order = NewOrder();
        var before = order.ConcurrencyStamp;
        order.ChangeStatus(OrderStatus.Confirmed, Now);
        Assert.NotEqual(before, order.ConcurrencyStamp);
    }
}

public class DeliveryPricingTests
{
    private static readonly DeliveryOptions Options = new() { FlatCharge = 40m, FreeDeliveryThreshold = 500m };

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 40)]
    [InlineData(499.99, 40)]
    [InlineData(500, 0)]
    [InlineData(1200, 0)]
    public void Calculate_AppliesThreshold(double subTotal, double expected) =>
        Assert.Equal((decimal)expected, DeliveryPricing.Calculate((decimal)subTotal, Options));

    [Fact]
    public void Calculate_ChargesAlways_WhenFreeDeliveryDisabled() =>
        Assert.Equal(40m, DeliveryPricing.Calculate(10_000m, new DeliveryOptions { FlatCharge = 40m, FreeDeliveryThreshold = 0m }));
}

public class CustomisationRulesTests
{
    private static Product BuildProduct(bool allowNotes = true)
    {
        var product = Product.Create("Cookie", "d", 1, 10m, 5, "box", true, allowNotes, DateTime.UtcNow);
        product.CustomisationGroups.Add(new CustomisationGroup
        {
            Id = 1, Name = "Sugar", IsRequired = true,
            Options = { new CustomisationOption { Id = 10, GroupId = 1, Name = "Regular" }, new CustomisationOption { Id = 11, GroupId = 1, Name = "Less" },
                        new CustomisationOption { Id = 12, GroupId = 1, Name = "None", IsActive = false } }
        });
        product.CustomisationGroups.Add(new CustomisationGroup
        {
            Id = 2, Name = "Salt", IsRequired = false,
            Options = { new CustomisationOption { Id = 20, GroupId = 2, Name = "Low" } }
        });
        return product;
    }

    [Fact]
    public void ValidSelection_ReturnsGroupAndOptionNames()
    {
        var result = CustomisationRules.Evaluate(BuildProduct(), new[] { 11, 20 }, "note");
        Assert.True(result.IsValid);
        Assert.Equal(new[] { "Sugar:Less", "Salt:Low" }, result.Selections.Select(s => $"{s.Group}:{s.Option}").ToArray());
    }

    [Fact]
    public void MissingRequiredGroup_IsInvalid() =>
        Assert.False(CustomisationRules.Evaluate(BuildProduct(), new[] { 20 }, null).IsValid);

    [Fact]
    public void InactiveOption_IsInvalid() =>
        Assert.False(CustomisationRules.Evaluate(BuildProduct(), new[] { 12 }, null).IsValid);

    [Fact]
    public void TwoOptionsFromOneGroup_IsInvalid() =>
        Assert.False(CustomisationRules.Evaluate(BuildProduct(), new[] { 10, 11 }, null).IsValid);

    [Fact]
    public void UnknownOption_IsInvalid() =>
        Assert.False(CustomisationRules.Evaluate(BuildProduct(), new[] { 10, 999 }, null).IsValid);

    [Fact]
    public void Notes_AreRejected_WhenNotAllowed() =>
        Assert.False(CustomisationRules.Evaluate(BuildProduct(allowNotes: false), new[] { 10 }, "extra").IsValid);
}

public class ImageSignatureTests
{
    [Fact]
    public void DetectsRealFormats()
    {
        Assert.Equal("image/png", ImageSignature.DetectContentType(Infrastructure.TestData.Png));
        Assert.Equal("image/jpeg", ImageSignature.DetectContentType(Infrastructure.TestData.Jpeg));
        Assert.Equal("image/webp", ImageSignature.DetectContentType(Infrastructure.TestData.WebP));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0xFF, 0xD8 })]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 })]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0x00 })]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 })] // RIFF WAVE
    public void RejectsEverythingElse(byte[] data) => Assert.Null(ImageSignature.DetectContentType(data));
}

public class EmailNotificationTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private static EmailNotification New(EmailNotificationType type = EmailNotificationType.OrderConfirmationCustomer) =>
        EmailNotification.Create(type, EmailRecipientType.Customer, "a@b.com", "s", "body", Guid.NewGuid().ToString(), null, Now);

    [Fact]
    public void Failures_BackOffExponentially_ThenGiveUp()
    {
        var message = New();
        var delay = TimeSpan.FromMinutes(1);

        message.MarkFailed("boom", Now, 3, delay);
        Assert.Equal(Now.AddMinutes(1), message.NextAttemptAt);
        message.MarkFailed("boom", Now, 3, delay);
        Assert.Equal(Now.AddMinutes(2), message.NextAttemptAt);
        Assert.Equal(EmailStatus.Pending, message.Status);

        message.MarkFailed("boom", Now, 3, delay);
        Assert.Equal(EmailStatus.Failed, message.Status);
        Assert.Equal(3, message.AttemptCount);
    }

    [Fact]
    public void MarkSent_ClearsSecretsFromPasswordResetMessages()
    {
        var reset = New(EmailNotificationType.PasswordReset);
        reset.MarkSent(Now);
        Assert.Equal(string.Empty, reset.Body);

        var order = New();
        order.MarkSent(Now);
        Assert.Equal("body", order.Body);
        Assert.Equal(EmailStatus.Sent, order.Status);
    }
}

public class CartDomainTests
{
    [Fact]
    public void AddOrMerge_MergesIdenticalLines_AndKeepsDifferentOnesSeparate()
    {
        var cart = new Cart();
        var now = DateTime.UtcNow;
        cart.AddOrMerge(1, 2, new[] { 5, 3 }, "note", now);
        cart.AddOrMerge(1, 1, new[] { 3, 5 }, " note ", now);   // same options (order-insensitive), same trimmed note
        cart.AddOrMerge(1, 1, new[] { 3 }, "note", now);
        cart.AddOrMerge(2, 1, Array.Empty<int>(), null, now);

        Assert.Equal(3, cart.Items.Count);
        Assert.Equal(3, cart.Items[0].Quantity);
        Assert.Throws<DomainException>(() => cart.AddOrMerge(1, 0, Array.Empty<int>(), null, now));
    }
}
