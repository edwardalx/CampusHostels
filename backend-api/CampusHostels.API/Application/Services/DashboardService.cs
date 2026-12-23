using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class DashboardService : IDashboardService
{
    private const double MaxRatingScore = 5;
    private readonly ApplicationDbContext _db;

    public DashboardService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardSummaryDto?> GetSummaryAsync(
        ManagerDataScope scope,
        int[]? selectedPropertyIds,
        CancellationToken cancellationToken)
    {
        var propertyIds = _db.Properties
            .AsNoTracking()
            .Where(property => scope.OwnerManagerId == null || property.OwnerManagerId == scope.OwnerManagerId)
            .Select(property => property.Id);

        if (selectedPropertyIds is { Length: > 0 })
        {
            var requestedIds = selectedPropertyIds.Distinct().ToArray();
            var authorizedCount = await propertyIds
                .Where(propertyId => requestedIds.Contains(propertyId))
                .Distinct()
                .CountAsync(cancellationToken);

            if (authorizedCount != requestedIds.Length)
            {
                return null;
            }

            propertyIds = propertyIds.Where(propertyId => requestedIds.Contains(propertyId));
        }

        var unitIds = _db.Units
            .AsNoTracking()
            .Where(unit => propertyIds.Contains(unit.PropertyId))
            .Select(unit => unit.Id);

        var now = DateTime.UtcNow;
        var today = now.Date;
        var yearStart = new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextYearStart = yearStart.AddYears(1);

        var units = await _db.Units
            .AsNoTracking()
            .Where(unit => unitIds.Contains(unit.Id))
            .Select(unit => new { unit.Id, BedsLeft = unit.BedsLeft ?? 0 })
            .ToListAsync(cancellationToken);
        var totalRooms = units.Count;

        var activeTenancies = _db.TenancyAgreements
            .AsNoTracking()
            .Where(tenancy => unitIds.Contains(tenancy.UnitId)
                && tenancy.IsActive
                && tenancy.TotalAmountPaid != null
                && tenancy.ContractStartDate <= now
                && (tenancy.ContractEndDate == null || tenancy.ContractEndDate >= today));
        var occupiedBedsByUnit = await activeTenancies
            .GroupBy(tenancy => tenancy.UnitId)
            .Select(group => new { UnitId = group.Key, OccupiedBeds = group.Count() })
            .ToDictionaryAsync(result => result.UnitId, result => result.OccupiedBeds, cancellationToken);
        var occupiedRooms = occupiedBedsByUnit.Count;
        var activeTenancyAgreements = occupiedBedsByUnit.Values.Sum();
        var availableBeds = units.Sum(unit => Math.Max(unit.BedsLeft, 0));

        var revenueByCurrency = await _db.Payments
            .AsNoTracking()
            .Where(payment => unitIds.Contains(payment.UnitId)
                && payment.Status == PaymentStatus.Success
                && payment.PaidAt >= yearStart
                && payment.PaidAt < nextYearStart)
            .GroupBy(payment => payment.Currency)
            .Select(group => new { Currency = group.Key, Amount = group.Sum(payment => payment.Amount) })
            .ToDictionaryAsync(result => result.Currency, result => result.Amount, cancellationToken);

        var activeTenanciesNotFullyPaid = await (
            from tenancy in activeTenancies
            join unit in _db.Units.AsNoTracking() on tenancy.UnitId equals unit.Id
            where unit.Cost.HasValue && tenancy.TotalAmountPaid!.Value < unit.Cost.Value
            select tenancy.Id)
            .CountAsync(cancellationToken);

        var ratings = _db.Ratings
            .AsNoTracking()
            .Where(rating => propertyIds.Contains(rating.PropertyId));
        var ratingCount = await ratings.CountAsync(cancellationToken);
        var rawAverage = await ratings.AverageAsync(rating => (double?)rating.Score, cancellationToken);
        double? averageRating = rawAverage is null ? null : Math.Round(rawAverage.Value, 2);

        return new DashboardSummaryDto
        {
            AverageRating = averageRating,
            RatingCount = ratingCount,
            RatingPercentage = averageRating is null ? null : Math.Round(averageRating.Value / MaxRatingScore * 100, 1),
            OccupiedRooms = occupiedRooms,
            TotalRooms = totalRooms,
            AvailableBeds = availableBeds,
            PropertyRevenueByCurrency = revenueByCurrency,
            ActiveTenancyAgreements = activeTenancyAgreements,
            ActiveTenants = activeTenancyAgreements,
            ActiveTenanciesNotFullyPaid = activeTenanciesNotFullyPaid,
            Year = now.Year
        };
    }

    public async Task<IReadOnlyList<OccupancyTrendPointDto>?> GetOccupancyTrendAsync(
        ManagerDataScope scope,
        int[]? selectedPropertyIds,
        CancellationToken cancellationToken)
    {
        var propertyIds = _db.Properties
            .AsNoTracking()
            .Where(property => scope.OwnerManagerId == null || property.OwnerManagerId == scope.OwnerManagerId)
            .Select(property => property.Id);

        if (selectedPropertyIds is { Length: > 0 })
        {
            var requestedIds = selectedPropertyIds.Distinct().ToArray();
            var authorizedCount = await propertyIds
                .Where(propertyId => requestedIds.Contains(propertyId))
                .Distinct()
                .CountAsync(cancellationToken);
            if (authorizedCount != requestedIds.Length)
            {
                return null;
            }

            propertyIds = propertyIds.Where(propertyId => requestedIds.Contains(propertyId));
        }

        var unitIds = _db.Units
            .AsNoTracking()
            .Where(unit => propertyIds.Contains(unit.PropertyId))
            .Select(unit => unit.Id);
        var totalBeds = await _db.Units
            .AsNoTracking()
            .Where(unit => propertyIds.Contains(unit.PropertyId))
            .SumAsync(unit => unit.MaxNoOfPeople ?? 0, cancellationToken);
        var currentYear = DateTime.UtcNow.Year;
        var trend = new List<OccupancyTrendPointDto>();

        for (var year = 2025; year <= currentYear; year++)
        {
            var asOfDate = year == currentYear
                ? DateTime.UtcNow
                : new DateTime(year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(-1);
            var bookedBeds = await _db.TenancyAgreements
                .AsNoTracking()
                .Where(tenancy => unitIds.Contains(tenancy.UnitId)
                    && tenancy.TotalAmountPaid != null
                    && tenancy.ContractStartDate <= asOfDate
                    && (tenancy.ContractEndDate == null || tenancy.ContractEndDate >= asOfDate))
                .CountAsync(cancellationToken);

            trend.Add(new OccupancyTrendPointDto
            {
                Year = year,
                AsOfDate = asOfDate,
                BookedBeds = bookedBeds,
                TotalBeds = totalBeds,
                OccupancyPercentage = totalBeds == 0 ? 0 : Math.Round(bookedBeds * 100m / totalBeds, 1)
            });
        }

        return trend;
    }
}
