using CampusHostels.API.Infrastructure.Data;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.BackgroundServices;

public class TenancyJob
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<TenancyJob> _logger;
    private readonly ITenancyRepository _repo;
    private readonly IUnitRepository _unitRepo;

    public TenancyJob(ApplicationDbContext db, ILogger<TenancyJob> logger, ITenancyRepository repo, IUnitRepository unitRepo)
    {
        _db = db;
        _logger = logger;
        _repo = repo;
        _unitRepo = unitRepo;
    }

    public async Task CheckTenancies()
    {
        var today = DateTime.UtcNow.Date;
        _logger.LogDebug("Tenancy check job started at {StartedAt}.", DateTime.UtcNow);
        var tenancies = _db.TenancyAgreements
            .Include(t => t.Unit)
            .Include(t => t.User)
            .ToList();
        var paidTenancies = tenancies.Where(t => t.TotalAmountPaid != null);
        foreach (var tenancy in paidTenancies)
        {
            // 🔔 Expiring soon
            var daysLeft = (tenancy.ContractEndDate - today)?.TotalDays;

            if (daysLeft <= 7 && daysLeft > 0)
            {
                _logger.LogInformation(
                    "Tenancy {TenancyId} for tenant {TenantId} expires in {DaysLeft} days.",
                    tenancy.Id, tenancy.TenantId, daysLeft);
            }
            var activeTenancies = await _repo.GetActiveTenanciesByUnitAsync(tenancy.Unit!.PropertyId, tenancy.UnitId);
            var unitOfPaid = await _unitRepo.GetByIdAsync(tenancy.UnitId);
            // var maxNoOfTenants = tenancies.FirstOrDefault()?.Unit?.MaxNoOfPeople ?? 0;
            var maxNoOfTenants = unitOfPaid!.MaxNoOfPeople ?? 0;
            var activeTenants = activeTenancies.Count(t => t.ContractEndDate >= today && t.TotalAmountPaid != null);
            _logger.LogDebug(
                "Unit {UnitId} has {ActiveTenants} active tenants of {MaxTenants} max while checking tenancy {TenancyId}.",
                tenancy.UnitId, activeTenants, maxNoOfTenants, tenancy.Id);
            tenancy.Unit.BedsLeft = tenancy.Unit.MaxNoOfPeople - activeTenants;
            // ❌ Expired
            if (tenancy.ContractEndDate < today && tenancy.IsActive)
            {
                tenancy.IsActive = false;


                if (activeTenants < maxNoOfTenants && tenancy.Unit != null)
                {
                    tenancy.Unit.Availability = true;
                }
                // if (tenancy.Unit != null)
                // {
                //     tenancy.Unit.Availability = true;
                // }

                _logger.LogInformation(
                    "Tenancy {TenancyId} ended for tenant {TenantId}; unit {UnitId} availability is {Availability}.",
                    tenancy.Id, tenancy.TenantId, tenancy.UnitId, tenancy.Unit?.Availability);
            }
            if (activeTenants >= maxNoOfTenants && tenancy.Unit != null)
            {
                tenancy.Unit.Availability = false;
            }
        }
        var allUnits = await _unitRepo.GetAllUnitsAsync();
        foreach (var unit in allUnits)
        {
            unit.BedsLeft ??= unit.MaxNoOfPeople;
        }
        await _db.SaveChangesAsync();
    }
}