using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Application.Interfaces;

public interface IMaintenanceService
{
    Task<IReadOnlyList<MaintenanceTenancyOptionDto>> GetMyTenanciesAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<MaintenanceCreateResult> CreateAsync(
        Guid tenantId,
        MaintenanceCreateDto dto,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<MyMaintenanceRequestDto>> GetMineAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<ManagedMaintenanceResponseDto> GetManagedAsync(
        ManagerDataScope scope,
        MaintenanceStatus? status,
        bool ascending,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<MaintenanceStatusUpdateResult?> UpdateStatusAsync(
        ManagerDataScope scope,
        int requestId,
        MaintenanceStatus status,
        CancellationToken cancellationToken);
}
