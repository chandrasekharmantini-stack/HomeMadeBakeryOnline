using Bakery.Application.Abstractions;
using Bakery.Application.Dtos;

namespace Bakery.Application.Services;

public interface ICustomerEnquiryService
{
    Task SubmitAsync(CustomerEnquiryRequest request, CancellationToken ct);
}

public sealed class CustomerEnquiryService : ICustomerEnquiryService
{
    private readonly IAdminConfigurationService _adminConfiguration;
    private readonly IEmailNotificationService _notifications;
    private readonly IUnitOfWork _uow;

    public CustomerEnquiryService(
        IAdminConfigurationService adminConfiguration, IEmailNotificationService notifications, IUnitOfWork uow)
    {
        _adminConfiguration = adminConfiguration;
        _notifications = notifications;
        _uow = uow;
    }

    public Task SubmitAsync(CustomerEnquiryRequest request, CancellationToken ct) =>
        SubmitTransactionAsync(request, ct);

    private async Task SubmitTransactionAsync(CustomerEnquiryRequest request, CancellationToken ct)
    {
        await _uow.ExecuteInTransactionAsync(async token =>
        {
            if (string.IsNullOrWhiteSpace(await _adminConfiguration.GetAdminEmailAsync(token)))
            {
                throw new InvalidOperationException("The customer enquiry cannot be queued because no active admin email is configured.");
            }

            await _notifications.QueueCustomerEnquiryAsync(request, token);
            await _uow.SaveChangesAsync(token);
            return true;
        }, ct);
    }
}
