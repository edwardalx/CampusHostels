using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class ManagedTenantsService : IManagedTenantsService
{
    private const int EndingSoonMonths = 3;
    private readonly ApplicationDbContext _db;

    public ManagedTenantsService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<ManagedTenantsResponseDto> GetManagedAsync(
        ManagerDataScope scope,
        bool sortByStartDate,
        bool descending,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var tenancies = _db.TenancyAgreements
            .AsNoTracking()
            .Where(tenancy => tenancy.User != null && tenancy.Property != null && tenancy.Unit != null)
            .Where(tenancy => scope.OwnerManagerId == null || tenancy.Property!.OwnerManagerId == scope.OwnerManagerId);

        var ordered = (sortByStartDate, descending) switch
        {
            (true, false) => tenancies.OrderBy(tenancy => tenancy.ContractStartDate).ThenBy(tenancy => tenancy.User!.LastName).ThenBy(tenancy => tenancy.User!.FirstName),
            (true, true) => tenancies.OrderByDescending(tenancy => tenancy.ContractStartDate).ThenBy(tenancy => tenancy.User!.LastName).ThenBy(tenancy => tenancy.User!.FirstName),
            (false, false) => tenancies.OrderBy(tenancy => tenancy.User!.FirstName).ThenBy(tenancy => tenancy.User!.LastName).ThenBy(tenancy => tenancy.ContractStartDate),
            (false, true) => tenancies.OrderByDescending(tenancy => tenancy.User!.FirstName).ThenByDescending(tenancy => tenancy.User!.LastName).ThenBy(tenancy => tenancy.ContractStartDate),
        };

        var now = DateTime.UtcNow;
        var today = now.Date;
        var endingSoonCutoff = today.AddMonths(EndingSoonMonths);
        var active = tenancies.Where(tenancy => tenancy.IsActive
            && tenancy.TotalAmountPaid != null
            && tenancy.ContractStartDate <= now
            && (tenancy.ContractEndDate == null || tenancy.ContractEndDate >= today));

        var totalCount = await tenancies.CountAsync(cancellationToken);
        var activeContracts = await active.CountAsync(cancellationToken);
        var endingSoon = await active.CountAsync(
            tenancy => tenancy.ContractEndDate != null && tenancy.ContractEndDate <= endingSoonCutoff,
            cancellationToken);

        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(tenancy => new
            {
                tenancy.Id,
                tenancy.TenantId,
                tenancy.User!.FirstName,
                tenancy.User.LastName,
                tenancy.User.Email,
                tenancy.User.PhoneNumber,
                tenancy.PropertyId,
                PropertyName = tenancy.Property!.Name,
                tenancy.Property.OwnerManagerId,
                tenancy.UnitId,
                tenancy.Unit!.RoomNumber,
                tenancy.ContractStartDate,
                tenancy.ContractEndDate,
                tenancy.IsActive,
                HasPaid = tenancy.TotalAmountPaid != null
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row =>
        {
            var isActiveContract = row.IsActive
                && row.HasPaid
                && row.ContractStartDate <= now
                && (row.ContractEndDate == null || row.ContractEndDate >= today);
            var status = !isActiveContract
                ? TenantContractStatus.Inactive
                : row.ContractEndDate != null && row.ContractEndDate <= endingSoonCutoff
                    ? TenantContractStatus.EndingSoon
                    : TenantContractStatus.Active;

            return new ManagedTenantDto
            {
                TenancyId = row.Id,
                TenantId = row.TenantId,
                FirstName = row.FirstName,
                LastName = row.LastName,
                Email = row.Email,
                PhoneNumber = row.PhoneNumber,
                PropertyId = row.PropertyId,
                PropertyName = row.PropertyName,
                OwnerManagerId = row.OwnerManagerId,
                UnitId = row.UnitId,
                RoomNumber = row.RoomNumber,
                ContractStartDate = row.ContractStartDate,
                ContractEndDate = row.ContractEndDate,
                Status = status
            };
        }).ToList();

        return new ManagedTenantsResponseDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            Summary = new TenantSummaryDto
            {
                ActiveContracts = activeContracts,
                EndingSoon = endingSoon
            }
        };
    }
}
