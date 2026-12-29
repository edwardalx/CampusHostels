using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class ManagedPropertiesService : IManagedPropertiesService
{
    private readonly ApplicationDbContext _db;
    private readonly IPropertyRepository _propertyRepository;

    public ManagedPropertiesService(ApplicationDbContext db, IPropertyRepository propertyRepository)
    {
        _db = db;
        _propertyRepository = propertyRepository;
    }

    public async Task<IReadOnlyList<ManagedPropertyDto>> GetManagedAsync(
        Guid? ownerManagerId,
        CancellationToken cancellationToken = default)
    {
        var properties = (await _propertyRepository.GetForManagerAsync(ownerManagerId, cancellationToken)).ToList();
        var propertyIds = properties.Select(property => property.Id).ToArray();
        var now = DateTime.UtcNow;
        var today = now.Date;

        var occupiedRoomsByProperty = await (
            from tenancy in _db.TenancyAgreements.AsNoTracking()
            join unit in _db.Units.AsNoTracking() on tenancy.UnitId equals unit.Id
            where propertyIds.Contains(unit.PropertyId)
                && tenancy.IsActive
                && tenancy.TotalAmountPaid != null
                && tenancy.ContractStartDate <= now
                && (tenancy.ContractEndDate == null || tenancy.ContractEndDate >= today)
            select new { unit.PropertyId, tenancy.UnitId })
            .Distinct()
            .GroupBy(item => item.PropertyId)
            .Select(group => new { PropertyId = group.Key, OccupiedRooms = group.Count() })
            .ToDictionaryAsync(item => item.PropertyId, item => item.OccupiedRooms, cancellationToken);

        var revenueRows = await (
            from payment in _db.Payments.AsNoTracking()
            join unit in _db.Units.AsNoTracking() on payment.UnitId equals unit.Id
            where propertyIds.Contains(unit.PropertyId)
                && payment.Status == PaymentStatus.Success
                && payment.PaidAt >= new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                && payment.PaidAt < new DateTime(now.Year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            group payment by new { unit.PropertyId, payment.Currency }
            into payments
            select new
            {
                payments.Key.PropertyId,
                payments.Key.Currency,
                Amount = payments.Sum(payment => payment.Amount)
            })
            .ToListAsync(cancellationToken);
        var revenueByProperty = revenueRows
            .GroupBy(row => row.PropertyId)
            .ToDictionary(
                group => group.Key,
                group => group.ToDictionary(row => row.Currency, row => row.Amount));

        return properties.Select(property =>
        {
            var totalRooms = property.Units.Count;
            var occupiedRooms = occupiedRoomsByProperty.GetValueOrDefault(property.Id);
            return new ManagedPropertyDto
            {
                Id = property.Id,
                Name = property.Name,
                Location = property.Location,
                ImageUrl = property.ImageUrl,
                ContactPhone = property.ContactPhone,
                WhatsAppNumber = property.WhatsAppNumber,
                OwnerManagerId = property.OwnerManagerId,
                NoOfUnits = totalRooms,
                NoOfFloors = property.NoOfFloors,
                AverageRating = property.AverageRating,
                Availability = property.Availability,
                StartingPrice = property.Units
                    .Where(unit => unit.Cost.HasValue)
                    .Select(unit => unit.Cost)
                    .Min() ?? property.StartingPrice,
                OccupiedRooms = occupiedRooms,
                OccupancyPercentage = totalRooms == 0 ? 0 : Math.Round(occupiedRooms * 100m / totalRooms, 1),
                RevenueByCurrency = revenueByProperty.GetValueOrDefault(property.Id) ?? []
            };
        }).ToList();
    }
}
