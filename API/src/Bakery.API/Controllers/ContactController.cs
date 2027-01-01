using Bakery.Application.Dtos;
using Bakery.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bakery.API.Controllers;

[ApiController]
[Route("api/contact")]
[Produces("application/json")]
public sealed class ContactController : ControllerBase
{
    private readonly ICustomerEnquiryService _enquiries;

    public ContactController(ICustomerEnquiryService enquiries) => _enquiries = enquiries;

    [HttpPost("enquiries")]
    [EnableRateLimiting("contact")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MessageResponse>> SubmitEnquiry(
        [FromBody] CustomerEnquiryRequest request, CancellationToken ct)
    {
        await _enquiries.SubmitAsync(request, ct);
        return Accepted(new MessageResponse("Your enquiry has been sent."));
    }
}
