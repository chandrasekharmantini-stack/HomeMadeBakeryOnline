using Bakery.Application.Dtos;
using Bakery.Domain.Entities;
using FluentValidation;

namespace Bakery.Application.Validators;

public sealed class SaveProductRequestValidator : AbstractValidator<SaveProductRequest>
{
    public SaveProductRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Product.MaxNameLength);
        RuleFor(x => x.Description).MaximumLength(Product.MaxDescriptionLength);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.Price).GreaterThan(0).LessThanOrEqualTo(1_000_000m).PrecisionScale(18, 2, false)
            .WithMessage("Price must have at most 2 decimal places.");
        RuleFor(x => x.AvailableQuantity).GreaterThanOrEqualTo(0).LessThanOrEqualTo(100_000);
        RuleFor(x => x.Unit).NotEmpty().MaximumLength(Product.MaxUnitLength);
        RuleFor(x => x.Ingredients!).SetValidator(new IngredientListValidator()).When(x => x.Ingredients is not null);
    }
}

public sealed class IngredientListValidator : AbstractValidator<List<string>>
{
    public IngredientListValidator()
    {
        RuleFor(x => x.Count).LessThanOrEqualTo(50).WithMessage("A product can have at most 50 ingredients.");
        RuleForEach(x => x).NotEmpty().MaximumLength(100);
    }
}

public sealed class ReplaceIngredientsRequestValidator : AbstractValidator<ReplaceIngredientsRequest>
{
    public ReplaceIngredientsRequestValidator()
    {
        RuleFor(x => x.Ingredients).NotNull().SetValidator(new IngredientListValidator());
    }
}

public sealed class UpdateStockRequestValidator : AbstractValidator<UpdateStockRequest>
{
    public UpdateStockRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => x.AvailableQuantity.HasValue != x.AdjustBy.HasValue || (!x.AvailableQuantity.HasValue && x.IsAvailable.HasValue))
            .WithMessage("Provide either availableQuantity or adjustBy (not both), optionally with isAvailable.");
        RuleFor(x => x.AvailableQuantity).InclusiveBetween(0, 100_000);
        RuleFor(x => x.AdjustBy).InclusiveBetween(-100_000, 100_000);
    }
}

public sealed class CreateCustomisationGroupRequestValidator : AbstractValidator<CreateCustomisationGroupRequest>
{
    public CreateCustomisationGroupRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Options!).Must(o => o.Count <= 20).WithMessage("A group can have at most 20 options.")
            .When(x => x.Options is not null);
        RuleForEach(x => x.Options!).ChildRules(o => o.RuleFor(i => i.Name).NotEmpty().MaximumLength(100))
            .When(x => x.Options is not null);
    }
}

public sealed class UpdateCustomisationGroupRequestValidator : AbstractValidator<UpdateCustomisationGroupRequest>
{
    public UpdateCustomisationGroupRequestValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
}

public sealed class CreateCustomisationOptionRequestValidator : AbstractValidator<CreateCustomisationOptionRequest>
{
    public CreateCustomisationOptionRequestValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
}

public sealed class UpdateCustomisationOptionRequestValidator : AbstractValidator<UpdateCustomisationOptionRequest>
{
    public UpdateCustomisationOptionRequestValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
}
