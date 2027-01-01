using System.Text.RegularExpressions;
using Bakery.Application.Dtos;
using Bakery.Domain.Enums;
using FluentValidation;

namespace Bakery.Application.Validators;

public static class OrderingLimits
{
    public const int MaxQuantityPerLine = 50;
    public const int MaxSpecialInstructionsLength = 500;
    public const int MaxRemarksLength = 500;
    public const int MaxRequestTextLength = 1000;
    public const int MaxOrderLines = 50;
}

public sealed class AddCartItemRequestValidator : AbstractValidator<AddCartItemRequest>
{
    public AddCartItemRequestValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.Quantity).InclusiveBetween(1, OrderingLimits.MaxQuantityPerLine);
        RuleFor(x => x.SpecialInstructions).MaximumLength(OrderingLimits.MaxSpecialInstructionsLength);
        RuleFor(x => x.OptionIds!).Must(ids => ids.Count <= 20).When(x => x.OptionIds is not null);
    }
}

public sealed class UpdateCartItemRequestValidator : AbstractValidator<UpdateCartItemRequest>
{
    public UpdateCartItemRequestValidator() =>
        RuleFor(x => x.Quantity).InclusiveBetween(1, OrderingLimits.MaxQuantityPerLine);
}

public sealed partial class SaveAddressRequestValidator : AbstractValidator<SaveAddressRequest>
{
    [GeneratedRegex("^[1-9][0-9]{5}$")]
    private static partial Regex PincodePattern();

    public SaveAddressRequestValidator()
    {
        RuleFor(x => x.AddressLine1).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AddressLine2).MaximumLength(200);
        RuleFor(x => x.City).NotEmpty().MaximumLength(100);
        RuleFor(x => x.State).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Pincode).NotEmpty().Matches(PincodePattern()).WithMessage("Pincode must be a valid 6-digit Indian pincode.");
        RuleFor(x => x.Landmark).MaximumLength(200);
        RuleFor(x => x.AddressType).IsInEnum();
    }
}

public sealed class PlaceOrderRequestValidator : AbstractValidator<PlaceOrderRequest>
{
    public PlaceOrderRequestValidator()
    {
        RuleFor(x => x.AddressId).GreaterThan(0);
        RuleFor(x => x.PaymentMethod).IsInEnum();
    }
}

public sealed class UpdateOrderStatusRequestValidator : AbstractValidator<UpdateOrderStatusRequest>
{
    public UpdateOrderStatusRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Remarks).MaximumLength(OrderingLimits.MaxRemarksLength);
    }
}

public sealed class UpdateOrderItemRequestValidator : AbstractValidator<UpdateOrderItemRequest>
{
    public UpdateOrderItemRequestValidator()
    {
        RuleFor(x => x).Must(x => x.ItemId.HasValue ^ x.ProductId.HasValue)
            .WithMessage("Each line needs exactly one of itemId (existing line) or productId (new line).");
        RuleFor(x => x.ItemId).GreaterThan(0).When(x => x.ItemId.HasValue);
        RuleFor(x => x.ProductId).GreaterThan(0).When(x => x.ProductId.HasValue);
        RuleFor(x => x.Quantity).InclusiveBetween(1, OrderingLimits.MaxQuantityPerLine);
        RuleFor(x => x.SpecialInstructions).MaximumLength(OrderingLimits.MaxSpecialInstructionsLength);
        RuleFor(x => x.OptionIds!).Must(ids => ids.Count <= 20).When(x => x.OptionIds is not null);
        RuleFor(x => x.OptionIds).Null().When(x => x.ItemId.HasValue)
            .WithMessage("Customisation options can only be chosen when adding a new product line.");
    }
}

public sealed class UpdateOrderRequestValidator : AbstractValidator<UpdateOrderRequest>
{
    public UpdateOrderRequestValidator()
    {
        RuleFor(x => x).Must(x => x.Items is not null || x.DeliveryAddress is not null || x.DeliveryCharge.HasValue)
            .WithMessage("Nothing to update: provide items, deliveryAddress or deliveryCharge.");
        RuleFor(x => x.Items!).NotEmpty().Must(items => items.Count <= OrderingLimits.MaxOrderLines)
            .WithMessage($"An order can have at most {OrderingLimits.MaxOrderLines} lines.")
            .Must(items => items.Where(i => i.ItemId.HasValue).Select(i => i.ItemId).Distinct().Count() == items.Count(i => i.ItemId.HasValue))
            .WithMessage("An existing line can only be listed once.")
            .When(x => x.Items is not null);
        RuleForEach(x => x.Items!).SetValidator(new UpdateOrderItemRequestValidator()).When(x => x.Items is not null);
        RuleFor(x => x.DeliveryAddress!).SetValidator(new SaveAddressRequestValidator()).When(x => x.DeliveryAddress is not null);
        RuleFor(x => x.DeliveryCharge!.Value).InclusiveBetween(0m, 100000m).When(x => x.DeliveryCharge.HasValue);
        RuleFor(x => x.Reason).MaximumLength(OrderingLimits.MaxRemarksLength);
    }
}

public sealed class SubmitOrderRequestRequestValidator : AbstractValidator<SubmitOrderRequestRequest>
{
    public SubmitOrderRequestRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(OrderingLimits.MaxRequestTextLength);
        RuleFor(x => x.RequestedChanges).MaximumLength(OrderingLimits.MaxRequestTextLength);
    }
}

public sealed class DecideOrderRequestRequestValidator : AbstractValidator<DecideOrderRequestRequest>
{
    public DecideOrderRequestRequestValidator()
    {
        RuleFor(x => x.Decision).Must(d => d is OrderRequestStatus.Approved or OrderRequestStatus.Rejected)
            .WithMessage("Decision must be Approved or Rejected.");
        RuleFor(x => x.Remarks).MaximumLength(OrderingLimits.MaxRemarksLength);
    }
}
