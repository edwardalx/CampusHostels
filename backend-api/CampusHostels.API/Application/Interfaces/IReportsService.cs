using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Models;

namespace CampusHostels.API.Application.Interfaces;

public interface IReportsService
{
    Task<RecentBookingsResponseDto> GetRecentBookingsAsync(
        ManagerDataScope scope,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ActivityPageDto> GetRecentActivityAsync(
        ManagerDataScope scope,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ExpiringTenanciesResponseDto> GetExpiringTenanciesAsync(
        ManagerDataScope scope,
        int withinDays,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<AlertCountsDto> GetAlertsAsync(
        ManagerDataScope scope,
        DateTime? since,
        CancellationToken cancellationToken);
}
