using Bakery.Application.Abstractions;
using Bakery.Application.Dtos;

namespace Bakery.Application.Services;

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(CancellationToken ct);
}

public sealed class DashboardService : IDashboardService
{
    private const int RecentOrderCount = 10;
    private readonly IDashboardRepository _dashboard;

    public DashboardService(IDashboardRepository dashboard) => _dashboard = dashboard;

    public async Task<DashboardDto> GetAsync(CancellationToken ct)
    {
        var counts = await _dashboard.GetCountsAsync(ct);
        var recent = await _dashboard.GetRecentOrdersAsync(RecentOrderCount, ct);
        return new DashboardDto(
            counts.TotalProducts, counts.AvailableProducts, counts.OutOfStockProducts,
            counts.TotalOrders, counts.PendingOrders, counts.ConfirmedOrders, counts.DeliveredOrders,
            recent.Select(OrderMapping.ToSummary).ToList());
    }
}
