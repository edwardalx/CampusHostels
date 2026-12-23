using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Models;

namespace CampusHostels.API.Application.Interfaces;

public interface IManagedTenantsService
{
    Task<ManagedTenantsResponseDto> GetManagedAsync(
        ManagerDataScope scope,
        bool sortByStartDate,
        bool descending,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}
