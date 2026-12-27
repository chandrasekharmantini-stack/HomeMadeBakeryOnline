using System.Text.RegularExpressions;
using Bakery.Application.Dtos;
using FluentValidation;

namespace Bakery.Application.Validators;

public static class OrderingLimits
{
    public const int MaxQuantityPerLine = 50;
    public const int MaxSpecialInstructionsLength = 500;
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
    public UpdateOrderStatusRequestValidator() => RuleFor(x => x.Status).IsInEnum();
}
