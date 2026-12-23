using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class ManagedPaymentsService : IManagedPaymentsService
{
    private readonly ApplicationDbContext _db;

    public ManagedPaymentsService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<ManagedPaymentsResponseDto> GetManagedAsync(
        ManagerDataScope scope,
        string sortKey,
        bool descending,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var scoped =
            from payment in _db.Payments.AsNoTracking()
            join unit in _db.Units.AsNoTracking() on payment.UnitId equals unit.Id
            join property in _db.Properties.AsNoTracking() on unit.PropertyId equals property.Id
            where scope.OwnerManagerId == null || property.OwnerManagerId == scope.OwnerManagerId
            select new { payment, unit, property };

        var rows =
            from item in scoped
            join user in _db.Users.AsNoTracking() on item.payment.TenantId equals user.TenantId into users
            from user in users.DefaultIfEmpty()
            select new
            {
                item.payment,
                item.unit,
                item.property,
                FirstName = user != null ? user.FirstName : "",
                LastName = user != null ? user.LastName : "",
                Date = item.payment.PaidAt ?? item.payment.CreatedAt
            };

        var term = search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(term))
        {
            rows = rows.Where(row =>
                (row.FirstName + " " + row.LastName).ToLower().Contains(term)
                || row.payment.Email.ToLower().Contains(term));
        }

        var ordered = (sortKey, descending) switch
        {
            ("amount", false) => rows.OrderBy(row => row.payment.Amount).ThenBy(row => row.payment.Id),
            ("amount", true) => rows.OrderByDescending(row => row.payment.Amount).ThenBy(row => row.payment.Id),
            ("name", false) => rows.OrderBy(row => row.FirstName).ThenBy(row => row.LastName).ThenBy(row => row.payment.Id),
            ("name", true) => rows.OrderByDescending(row => row.FirstName).ThenByDescending(row => row.LastName).ThenBy(row => row.payment.Id),
            (_, false) => rows.OrderBy(row => row.Date).ThenBy(row => row.payment.Id),
            _ => rows.OrderByDescending(row => row.Date).ThenBy(row => row.payment.Id),
        };

        var totalCount = await rows.CountAsync(cancellationToken);
        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new ManagedPaymentDto
            {
                PaymentId = row.payment.Id,
                Reference = row.payment.Reference,
                TenantId = row.payment.TenantId,
                TenantName = (row.FirstName + " " + row.LastName).Trim(),
                Email = row.payment.Email,
                PropertyId = row.property.Id,
                PropertyName = row.property.Name,
                OwnerManagerId = row.property.OwnerManagerId,
                UnitId = row.unit.Id,
                RoomNumber = row.unit.RoomNumber,
                Amount = row.payment.Amount,
                Currency = row.payment.Currency,
                Status = row.payment.Status.ToString(),
                Channel = row.payment.Channel,
                Date = row.Date
            })
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var yearStart = new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextYearStart = yearStart.AddYears(1);
        var collected = await scoped
            .Where(row => row.payment.Status == PaymentStatus.Success
                && row.payment.PaidAt >= yearStart
                && row.payment.PaidAt < nextYearStart)
            .GroupBy(row => row.payment.Currency)
            .Select(group => new { Currency = group.Key, Amount = group.Sum(row => row.payment.Amount) })
            .ToDictionaryAsync(row => row.Currency, row => row.Amount, cancellationToken);
        var pending = await scoped.CountAsync(row => row.payment.Status == PaymentStatus.Pending, cancellationToken);
        var failed = await scoped.CountAsync(row => row.payment.Status == PaymentStatus.Failed, cancellationToken);

        return new ManagedPaymentsResponseDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            Summary = new PaymentSummaryDto
            {
                CollectedThisYearByCurrency = collected,
                Pending = pending,
                Failed = failed,
                Year = now.Year
            }
        };
    }
}
