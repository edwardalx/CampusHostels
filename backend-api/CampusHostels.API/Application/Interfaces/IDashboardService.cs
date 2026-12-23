using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Models;

namespace CampusHostels.API.Application.Interfaces;

public interface IDashboardService
{
    Task<DashboardSummaryDto?> GetSummaryAsync(
        ManagerDataScope scope,
        int[]? selectedPropertyIds,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<OccupancyTrendPointDto>?> GetOccupancyTrendAsync(
        ManagerDataScope scope,
        int[]? selectedPropertyIds,
        CancellationToken cancellationToken);
}
