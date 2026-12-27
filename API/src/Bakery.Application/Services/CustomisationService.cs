using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

public interface ICustomisationService
{
    Task<CustomisationGroupDto> AddGroupAsync(int productId, CreateCustomisationGroupRequest request, CancellationToken ct);
    Task<CustomisationGroupDto> UpdateGroupAsync(int productId, int groupId, UpdateCustomisationGroupRequest request, CancellationToken ct);
    Task DeleteGroupAsync(int productId, int groupId, CancellationToken ct);
    Task<CustomisationGroupDto> AddOptionAsync(int productId, int groupId, CreateCustomisationOptionRequest request, CancellationToken ct);
    Task<CustomisationGroupDto> UpdateOptionAsync(int productId, int groupId, int optionId, UpdateCustomisationOptionRequest request, CancellationToken ct);
    Task DeleteOptionAsync(int productId, int groupId, int optionId, CancellationToken ct);
}

/// <summary>Admin configuration of the customisation choices offered for each individual product.</summary>
public sealed class CustomisationService : ICustomisationService
{
    private const int MaxGroupsPerProduct = 10;
    private const int MaxOptionsPerGroup = 20;

    private readonly IProductRepository _products;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;

    public CustomisationService(IProductRepository products, IUnitOfWork uow, TimeProvider clock)
    {
        _products = products;
        _uow = uow;
        _clock = clock;
    }

    public async Task<CustomisationGroupDto> AddGroupAsync(int productId, CreateCustomisationGroupRequest request, CancellationToken ct)
    {
        var product = await _products.GetDetailsAsync(productId, track: true, ct) ?? throw new NotFoundException("Product not found.");

        var name = request.Name.Trim();
        if (product.CustomisationGroups.Count >= MaxGroupsPerProduct)
            throw new BusinessRuleException($"A product can have at most {MaxGroupsPerProduct} customisation groups.");
        if (product.CustomisationGroups.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException($"A customisation group named '{name}' already exists for this product.");

        var optionNames = (request.Options ?? new List<OptionInput>()).Select(o => o.Name.Trim()).ToList();
        if (optionNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != optionNames.Count)
            throw new RequestValidationException("options", "Option names must be unique within a group.");

        var group = new CustomisationGroup { Name = name, IsRequired = request.IsRequired, SortOrder = request.SortOrder };
        foreach (var option in request.Options ?? new List<OptionInput>())
        {
            group.Options.Add(new CustomisationOption { Name = option.Name.Trim(), SortOrder = option.SortOrder, IsActive = true });
        }

        product.CustomisationGroups.Add(group);
        product.Touch(Now);
        await _uow.SaveChangesAsync(ct);
        return ProductMapping.ToGroupDto(group, isAdmin: true);
    }

    public async Task<CustomisationGroupDto> UpdateGroupAsync(int productId, int groupId, UpdateCustomisationGroupRequest request, CancellationToken ct)
    {
        var group = await GetGroupAsync(productId, groupId, ct);
        var name = request.Name.Trim();

        var product = await _products.GetDetailsAsync(productId, track: true, ct);
        if (product!.CustomisationGroups.Any(g => g.Id != groupId && g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException($"A customisation group named '{name}' already exists for this product.");

        group.Name = name;
        group.IsRequired = request.IsRequired;
        group.SortOrder = request.SortOrder;
        await _uow.SaveChangesAsync(ct);
        return ProductMapping.ToGroupDto(group, isAdmin: true);
    }

    public async Task DeleteGroupAsync(int productId, int groupId, CancellationToken ct)
    {
        var group = await GetGroupAsync(productId, groupId, ct);
        _products.RemoveGroup(group);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<CustomisationGroupDto> AddOptionAsync(int productId, int groupId, CreateCustomisationOptionRequest request, CancellationToken ct)
    {
        var group = await GetGroupAsync(productId, groupId, ct);
        var name = request.Name.Trim();

        if (group.Options.Count >= MaxOptionsPerGroup)
            throw new BusinessRuleException($"A group can have at most {MaxOptionsPerGroup} options.");
        if (group.Options.Any(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException($"An option named '{name}' already exists in this group.");

        group.Options.Add(new CustomisationOption { Name = name, SortOrder = request.SortOrder, IsActive = true });
        await _uow.SaveChangesAsync(ct);
        return ProductMapping.ToGroupDto(group, isAdmin: true);
    }

    public async Task<CustomisationGroupDto> UpdateOptionAsync(int productId, int groupId, int optionId, UpdateCustomisationOptionRequest request, CancellationToken ct)
    {
        var group = await GetGroupAsync(productId, groupId, ct);
        var option = group.Options.FirstOrDefault(o => o.Id == optionId) ?? throw new NotFoundException("Option not found.");
        var name = request.Name.Trim();

        if (group.Options.Any(o => o.Id != optionId && o.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException($"An option named '{name}' already exists in this group.");

        option.Name = name;
        option.SortOrder = request.SortOrder;
        option.IsActive = request.IsActive;
        await _uow.SaveChangesAsync(ct);
        return ProductMapping.ToGroupDto(group, isAdmin: true);
    }

    public async Task DeleteOptionAsync(int productId, int groupId, int optionId, CancellationToken ct)
    {
        var group = await GetGroupAsync(productId, groupId, ct);
        var option = group.Options.FirstOrDefault(o => o.Id == optionId) ?? throw new NotFoundException("Option not found.");
        _products.RemoveOption(option);
        await _uow.SaveChangesAsync(ct);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private async Task<CustomisationGroup> GetGroupAsync(int productId, int groupId, CancellationToken ct) =>
        await _products.GetGroupAsync(productId, groupId, ct) ?? throw new NotFoundException("Customisation group not found.");
}
