using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Application.Validators;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

public static class DeliveryPricing
{
    /// <summary>Server-side delivery charge. Free at/above the threshold, and zero for an empty basket.</summary>
    public static decimal Calculate(decimal subTotal, DeliveryOptions options)
    {
        if (subTotal <= 0) return 0m;
        if (options.FreeDeliveryThreshold > 0 && subTotal >= options.FreeDeliveryThreshold) return 0m;
        return decimal.Round(options.FlatCharge, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed record CustomisationEvaluation(IReadOnlyList<CustomisationSelection> Selections, IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Backend validation of a customer's customisation choices against what the admin configured for the product.</summary>
public static class CustomisationRules
{
    public static CustomisationEvaluation Evaluate(Product product, IEnumerable<int> optionIds, string? specialInstructions)
    {
        var errors = new List<string>();
        var selections = new List<CustomisationSelection>();
        var chosen = optionIds.Distinct().ToList();

        var optionLookup = product.CustomisationGroups
            .SelectMany(g => g.Options.Select(o => (Group: g, Option: o)))
            .ToDictionary(x => x.Option.Id);

        var chosenByGroup = new Dictionary<int, List<CustomisationOption>>();
        foreach (var id in chosen)
        {
            if (!optionLookup.TryGetValue(id, out var match) || !match.Option.IsActive)
            {
                errors.Add($"Customisation option {id} is not available for '{product.Name}'.");
                continue;
            }

            if (!chosenByGroup.TryGetValue(match.Group.Id, out var list)) chosenByGroup[match.Group.Id] = list = new List<CustomisationOption>();
            list.Add(match.Option);
        }

        foreach (var group in product.CustomisationGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Id))
        {
            chosenByGroup.TryGetValue(group.Id, out var picks);
            if (picks is { Count: > 1 })
            {
                errors.Add($"Only one '{group.Name}' option can be selected.");
            }
            else if (picks is { Count: 1 })
            {
                selections.Add(new CustomisationSelection(group.Name, picks[0].Name));
            }
            else if (group.IsRequired && group.Options.Any(o => o.IsActive))
            {
                errors.Add($"Please choose a '{group.Name}' option.");
            }
        }

        if (!string.IsNullOrWhiteSpace(specialInstructions))
        {
            if (!product.AllowSpecialInstructions)
                errors.Add($"'{product.Name}' does not accept additional instructions.");
            else if (specialInstructions.Trim().Length > OrderingLimits.MaxSpecialInstructionsLength)
                errors.Add($"Additional instructions cannot exceed {OrderingLimits.MaxSpecialInstructionsLength} characters.");
        }

        return new CustomisationEvaluation(selections, errors);
    }
}
