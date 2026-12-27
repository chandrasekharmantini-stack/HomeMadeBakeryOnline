using Bakery.API.Extensions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.API.Controllers;

/// <summary>Shopping cart of the signed-in customer. The cart owner always comes from the token, never from the request.</summary>
[ApiController]
[Route("api/cart")]
[Authorize(Roles = Roles.Customer)]
[Produces("application/json")]
public sealed class CartController : ControllerBase
{
    private readonly ICartService _cart;

    public CartController(ICartService cart) => _cart = cart;

    /// <summary>Gets the cart with server-calculated subtotal, delivery charge and total.</summary>
    [HttpGet]
    public async Task<ActionResult<CartDto>> Get(CancellationToken ct) =>
        Ok(await _cart.GetCartAsync(User.GetUserId(), ct));

    [HttpPost("items")]
    public async Task<ActionResult<CartDto>> AddItem([FromBody] AddCartItemRequest request, CancellationToken ct) =>
        Ok(await _cart.AddItemAsync(User.GetUserId(), request, ct));

    [HttpPut("items/{itemId:int}")]
    public async Task<ActionResult<CartDto>> UpdateQuantity(int itemId, [FromBody] UpdateCartItemRequest request, CancellationToken ct) =>
        Ok(await _cart.UpdateQuantityAsync(User.GetUserId(), itemId, request, ct));

    [HttpDelete("items/{itemId:int}")]
    public async Task<ActionResult<CartDto>> RemoveItem(int itemId, CancellationToken ct) =>
        Ok(await _cart.RemoveItemAsync(User.GetUserId(), itemId, ct));

    [HttpDelete]
    public async Task<ActionResult<CartDto>> Clear(CancellationToken ct) =>
        Ok(await _cart.ClearAsync(User.GetUserId(), ct));
}

[ApiController]
[Route("api/addresses")]
[Authorize(Roles = Roles.Customer)]
[Produces("application/json")]
public sealed class AddressesController : ControllerBase
{
    private readonly IAddressService _addresses;

    public AddressesController(IAddressService addresses) => _addresses = addresses;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AddressDto>>> List(CancellationToken ct) =>
        Ok(await _addresses.ListAsync(User.GetUserId(), ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AddressDto>> Get(int id, CancellationToken ct) =>
        Ok(await _addresses.GetAsync(User.GetUserId(), id, ct));

    [HttpPost]
    [ProducesResponseType(typeof(AddressDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<AddressDto>> Add([FromBody] SaveAddressRequest request, CancellationToken ct)
    {
        var address = await _addresses.AddAsync(User.GetUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = address.Id }, address);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<AddressDto>> Update(int id, [FromBody] SaveAddressRequest request, CancellationToken ct) =>
        Ok(await _addresses.UpdateAsync(User.GetUserId(), id, request, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await _addresses.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpPut("{id:int}/default")]
    public async Task<ActionResult<AddressDto>> SetDefault(int id, CancellationToken ct) =>
        Ok(await _addresses.SetDefaultAsync(User.GetUserId(), id, ct));
}
