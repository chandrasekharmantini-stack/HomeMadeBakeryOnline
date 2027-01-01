namespace Bakery.Application.Abstractions;

public interface IAdminConfigurationService
{
    Task<string?> GetAdminEmailAsync(CancellationToken ct);
    Task ChangeAdminEmailAsync(string email, CancellationToken ct);
}
