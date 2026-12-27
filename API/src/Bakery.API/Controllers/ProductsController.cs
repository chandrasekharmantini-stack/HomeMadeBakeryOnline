using Bakery.API.Extensions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.API.Controllers;

[ApiController]
[Produces("application/json")]
public sealed class CategoriesController : ControllerBase
{
    private readonly IProductService _products;

    public CategoriesController(IProductService products) => _products = products;

    /// <summary>Lists product categories.</summary>
    [HttpGet("api/categories")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAll(CancellationToken ct) =>
        Ok(await _products.GetCategoriesAsync(ct));
}

[ApiController]
[Route("api/products")]
[Produces("application/json")]
public sealed class ProductsController : ControllerBase
{
    private readonly IProductService _products;
    private readonly IAuthorizationService _authorization;

    public ProductsController(IProductService products, IAuthorizationService authorization)
    {
        _products = products;
        _authorization = authorization;
    }

    // Unavailable products and inactive options are only revealed to the real (password-changed) admin.
    private async Task<bool> IsAdminAsync() => (await _authorization.AuthorizeAsync(User, Policies.AdminOnly)).Succeeded;

    /// <summary>Lists products. Customers see only available products; Admins see all.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<PagedResult<ProductListItemDto>>> List(
        [FromQuery] int? categoryId, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        Ok(await _products.ListAsync(categoryId, search, await IsAdminAsync(), page, pageSize, ct));

    /// <summary>Gets product details including ingredients and the customisation options offered for this product.</summary>
    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<ProductDto>> GetById(int id, CancellationToken ct) =>
        Ok(await _products.GetAsync(id, await IsAdminAsync(), ct));

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductDto>> Create([FromBody] SaveProductRequest request, CancellationToken ct)
    {
        var product = await _products.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ProductDto>> Update(int id, [FromBody] SaveProductRequest request, CancellationToken ct) =>
        Ok(await _products.UpdateAsync(id, request, ct));

    /// <summary>Soft-deletes a product (order history keeps its snapshot).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await _products.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Sets (availableQuantity) or adjusts (adjustBy) stock atomically, and optionally toggles availability.</summary>
    [HttpPatch("{id:int}/stock")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ProductDto>> UpdateStock(int id, [FromBody] UpdateStockRequest request, CancellationToken ct) =>
        Ok(await _products.UpdateStockAsync(id, request, ct));

    /// <summary>Replaces the ingredient list of a product.</summary>
    [HttpPut("{id:int}/ingredients")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ProductDto>> ReplaceIngredients(int id, [FromBody] ReplaceIngredientsRequest request, CancellationToken ct) =>
        Ok(await _products.ReplaceIngredientsAsync(id, request, ct));

    /// <summary>Uploads a JPEG, PNG or WebP image. Type is verified from file content, not name or extension.</summary>
    [HttpPost("{id:int}/images")]
    [Authorize(Policy = Policies.AdminOnly)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ProductDto>> UploadImage(
        int id, IFormFile file, [FromForm] bool isPrimary = false, CancellationToken ct = default)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _products.UploadImageAsync(id, stream, file.ContentType, isPrimary, ct));
    }

    [HttpDelete("{id:int}/images/{imageId:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> DeleteImage(int id, int imageId, CancellationToken ct)
    {
        await _products.DeleteImageAsync(id, imageId, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/products/{productId:int}/customisation-groups")]
[Authorize(Policy = Policies.AdminOnly)]
[Produces("application/json")]
public sealed class CustomisationController : ControllerBase
{
    private readonly ICustomisationService _service;

    public CustomisationController(ICustomisationService service) => _service = service;

    /// <summary>Adds a customisation group (e.g. "Sugar level") with optional options to one product.</summary>
    [HttpPost]
    public async Task<ActionResult<CustomisationGroupDto>> AddGroup(int productId, [FromBody] CreateCustomisationGroupRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await _service.AddGroupAsync(productId, request, ct));

    [HttpPut("{groupId:int}")]
    public async Task<ActionResult<CustomisationGroupDto>> UpdateGroup(int productId, int groupId, [FromBody] UpdateCustomisationGroupRequest request, CancellationToken ct) =>
        Ok(await _service.UpdateGroupAsync(productId, groupId, request, ct));

    [HttpDelete("{groupId:int}")]
    public async Task<IActionResult> DeleteGroup(int productId, int groupId, CancellationToken ct)
    {
        await _service.DeleteGroupAsync(productId, groupId, ct);
        return NoContent();
    }

    [HttpPost("{groupId:int}/options")]
    public async Task<ActionResult<CustomisationGroupDto>> AddOption(int productId, int groupId, [FromBody] CreateCustomisationOptionRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await _service.AddOptionAsync(productId, groupId, request, ct));

    [HttpPut("{groupId:int}/options/{optionId:int}")]
    public async Task<ActionResult<CustomisationGroupDto>> UpdateOption(int productId, int groupId, int optionId, [FromBody] UpdateCustomisationOptionRequest request, CancellationToken ct) =>
        Ok(await _service.UpdateOptionAsync(productId, groupId, optionId, request, ct));

    [HttpDelete("{groupId:int}/options/{optionId:int}")]
    public async Task<IActionResult> DeleteOption(int productId, int groupId, int optionId, CancellationToken ct)
    {
        await _service.DeleteOptionAsync(productId, groupId, optionId, ct);
        return NoContent();
    }
}
