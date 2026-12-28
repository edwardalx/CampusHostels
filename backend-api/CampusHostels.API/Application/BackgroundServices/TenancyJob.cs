using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.BackgroundServices;

/// <summary>
/// Daily housekeeping for tenancies. It only touches what has changed: tenancies that are still marked active but
/// whose end date has passed are closed, and only the units those tenancies belonged to have their beds and
/// availability recalculated (one grouped query per batch, no per-tenancy queries). Cost therefore grows with the
/// number of tenancies that ended, not with the total number of tenancies or units.
/// </summary>
public class TenancyJob
{
    private const int BatchSize = 500;

    private readonly ApplicationDbContext _db;
    private readonly ILogger<TenancyJob> _logger;
    private readonly TimeProvider _clock;

    public TenancyJob(ApplicationDbContext db, ILogger<TenancyJob> logger, TimeProvider? clock = null)
    {
        _db = db;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task CheckTenancies(CancellationToken cancellationToken = default)
    {
        var today = _clock.GetUtcNow().UtcDateTime.Date;
        var closed = 0;

        while (true)
        {
            // Closed tenancies drop out of this query, so each pass moves on to the next batch.
            var expired = await _db.TenancyAgreements
                .Where(t => t.IsActive && t.ContractEndDate != null && t.ContractEndDate < today)
                .OrderBy(t => t.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            if (expired.Count == 0) break;

            foreach (var tenancy in expired)
            {
                tenancy.IsActive = false;
            }

            var unitIds = expired.Select(t => t.UnitId).Distinct().ToList();

            // Paid tenancies still running today, per affected unit.
            var occupied = await _db.TenancyAgreements
                .AsNoTracking()
                .Where(t => unitIds.Contains(t.UnitId) && t.TotalAmountPaid != null && t.ContractEndDate >= today)
                .GroupBy(t => t.UnitId)
                .Select(g => new { UnitId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UnitId, x => x.Count, cancellationToken);

            var units = await _db.Units.Where(u => unitIds.Contains(u.Id)).ToListAsync(cancellationToken);
            foreach (var unit in units)
            {
                var max = unit.MaxNoOfPeople ?? 0;
                var active = occupied.GetValueOrDefault(unit.Id);
                unit.BedsLeft = max - active;
                unit.Availability = active < max;
            }

            await _db.SaveChangesAsync(cancellationToken);
            closed += expired.Count;
        }

        // Units that were never given a bed count start with all beds free.
        var uninitialised = await _db.Units.Where(u => u.BedsLeft == null).ToListAsync(cancellationToken);
        foreach (var unit in uninitialised)
        {
            unit.BedsLeft = unit.MaxNoOfPeople;
        }
        if (uninitialised.Count > 0) await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Tenancy check finished: {Closed} tenancies closed, {Initialised} units initialised.", closed, uninitialised.Count);
    }
}
