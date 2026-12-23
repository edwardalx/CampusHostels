using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Models;

namespace CampusHostels.API.Application.Interfaces;

public interface IManagedPaymentsService
{
    Task<ManagedPaymentsResponseDto> GetManagedAsync(
        ManagerDataScope scope,
        string sortKey,
        bool descending,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}
