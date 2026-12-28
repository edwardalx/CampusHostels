using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class ReportsService : IReportsService
{
    private readonly ApplicationDbContext _db;

    public ReportsService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<RecentBookingsResponseDto> GetRecentBookingsAsync(
        ManagerDataScope scope,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var bookings = ScopedBookings(scope);
        var totalCount = await bookings.CountAsync(cancellationToken);
        var rows = await bookings
            .OrderByDescending(tenancy => tenancy.CreatedAt)
            .ThenByDescending(tenancy => tenancy.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(tenancy => new
            {
                tenancy.Id,
                tenancy.User!.FirstName,
                tenancy.User.LastName,
                PropertyName = tenancy.Property!.Name,
                tenancy.Unit!.RoomNumber,
                tenancy.ContractStartDate,
                tenancy.ContractEndDate,
                tenancy.IsActive,
                HasPaid = tenancy.TotalAmountPaid != null
            })
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var items = rows.Select(row => new RecentBookingDto
        {
            TenancyId = row.Id,
            TenantName = $"{row.FirstName} {row.LastName}".Trim(),
            PropertyName = row.PropertyName,
            RoomNumber = row.RoomNumber,
            ContractStartDate = row.ContractStartDate,
            ContractEndDate = row.ContractEndDate,
            Status = BookingStatusFor(row.IsActive, row.HasPaid, row.ContractStartDate, row.ContractEndDate, now)
        }).ToList();

        return new RecentBookingsResponseDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ActivityPageDto> GetRecentActivityAsync(
        ManagerDataScope scope,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var window = page * pageSize;

        var bookings = ScopedBookings(scope);
        var payments = ScopedPayments(scope);
        var maintenance = ScopedMaintenance(scope);

        var totalCount = await bookings.CountAsync(cancellationToken)
            + await payments.CountAsync(cancellationToken)
            + await maintenance.CountAsync(cancellationToken);

        var bookingRows = await bookings
            .OrderByDescending(tenancy => tenancy.CreatedAt)
            .ThenByDescending(tenancy => tenancy.Id)
            .Take(window)
            .Select(tenancy => new
            {
                tenancy.User!.FirstName,
                tenancy.User.LastName,
                PropertyName = tenancy.Property!.Name,
                tenancy.Unit!.RoomNumber,
                tenancy.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var paymentRows = await payments
            .OrderByDescending(payment => payment.OccurredAt)
            .ThenByDescending(payment => payment.Id)
            .Take(window)
            .ToListAsync(cancellationToken);

        var maintenanceRows = await maintenance
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(window)
            .Select(request => new
            {
                request.Category,
                request.Title,
                PropertyName = request.Property!.Name,
                request.Unit!.RoomNumber,
                request.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var items = bookingRows
            .Select(row => new ActivityItemDto
            {
                Type = "Booking",
                Title = "New booking",
                Detail = $"{row.FirstName} {row.LastName} booked room {row.RoomNumber ?? "-"} at {row.PropertyName}",
                OccurredAt = row.CreatedAt
            })
            .Concat(paymentRows.Select(row => new ActivityItemDto
            {
                Type = "Payment",
                Title = row.Status switch
                {
                    PaymentStatus.Success => "Payment received",
                    PaymentStatus.Failed => "Payment failed",
                    _ => "Payment pending"
                },
                Detail = $"{row.Currency} {row.Amount:N2} from {(string.IsNullOrWhiteSpace(row.FirstName + row.LastName) ? "unknown tenant" : $"{row.FirstName} {row.LastName}".Trim())} · {row.PropertyName}",
                OccurredAt = row.OccurredAt
            }))
            .Concat(maintenanceRows.Select(row => new ActivityItemDto
            {
                Type = "Maintenance",
                Title = "Maintenance request",
                Detail = $"{row.Category}: {row.Title} · room {row.RoomNumber ?? "-"} at {row.PropertyName}",
                OccurredAt = row.CreatedAt
            }))
            .OrderByDescending(item => item.OccurredAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new ActivityPageDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<AlertCountsDto> GetAlertsAsync(
        ManagerDataScope scope,
        DateTime? since,
        CancellationToken cancellationToken)
    {
        var openMaintenance = await ScopedMaintenance(scope)
            .CountAsync(request => request.Status == MaintenanceStatus.Open, cancellationToken);

        var newActivity = 0;
        if (since.HasValue)
        {
            var cutoff = since.Value.ToUniversalTime();
            newActivity =
                await ScopedBookings(scope).CountAsync(tenancy => tenancy.CreatedAt > cutoff, cancellationToken)
                + await ScopedPayments(scope).CountAsync(payment => payment.OccurredAt > cutoff, cancellationToken)
                + await ScopedMaintenance(scope).CountAsync(request => request.CreatedAt > cutoff, cancellationToken);
        }

        var today = DateTime.UtcNow.Date;
        var expiringSoon = await ScopedExpiring(scope, today, 7).CountAsync(cancellationToken);

        return new AlertCountsDto { NewActivity = newActivity, OpenMaintenance = openMaintenance, ExpiringSoon = expiringSoon };
    }

    public async Task<ExpiringTenanciesResponseDto> GetExpiringTenanciesAsync(
        ManagerDataScope scope,
        int withinDays,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var today = DateTime.UtcNow.Date;
        var expiring = ScopedExpiring(scope, today, withinDays);

        var totalCount = await expiring.CountAsync(cancellationToken);

        // Severity buckets are by whole days left, so count them with date boundaries.
        var criticalLimit = today.AddDays(8);
        var warningLimit = today.AddDays(31);
        var summary = new ExpiringSummaryDto
        {
            Critical = await expiring.CountAsync(t => t.ContractEndDate < criticalLimit, cancellationToken),
            Warning = await expiring.CountAsync(t => t.ContractEndDate >= criticalLimit && t.ContractEndDate < warningLimit, cancellationToken),
            Notice = await expiring.CountAsync(t => t.ContractEndDate >= warningLimit, cancellationToken)
        };

        var rows = await expiring
            .OrderBy(t => t.ContractEndDate)
            .ThenBy(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new
            {
                t.Id,
                t.User!.FirstName,
                t.User.LastName,
                t.User.PhoneNumber,
                PropertyName = t.Property!.Name,
                t.Unit!.RoomNumber,
                End = t.ContractEndDate!.Value
            })
            .ToListAsync(cancellationToken);

        var ids = rows.Select(r => r.Id).ToList();
        var reminders = (await _db.TenancyReminders
                .AsNoTracking()
                .Where(r => ids.Contains(r.TenancyAgreementId))
                .Select(r => new { r.TenancyAgreementId, r.DaysBefore })
                .ToListAsync(cancellationToken))
            .GroupBy(r => r.TenancyAgreementId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.DaysBefore).OrderByDescending(d => d).ToList());

        var items = rows.Select(row =>
        {
            var daysLeft = Math.Max((row.End.Date - today).Days, 0);
            return new ExpiringTenancyDto
            {
                TenancyId = row.Id,
                TenantName = $"{row.FirstName} {row.LastName}".Trim(),
                TenantPhone = string.IsNullOrWhiteSpace(row.PhoneNumber) ? null : row.PhoneNumber,
                PropertyName = row.PropertyName,
                RoomNumber = row.RoomNumber,
                ContractEndDate = row.End,
                DaysLeft = daysLeft,
                Severity = ExpirySeverity.For(daysLeft),
                RemindersSent = reminders.GetValueOrDefault(row.Id) ?? []
            };
        }).ToList();

        return new ExpiringTenanciesResponseDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            Summary = summary
        };
    }

    /// <summary>Active, paid tenancies whose end date falls between today and <paramref name="withinDays"/> days from now.</summary>
    private IQueryable<Domain.Entities.TenancyAgreement> ScopedExpiring(ManagerDataScope scope, DateTime today, int withinDays)
    {
        var limit = today.AddDays(withinDays + 1);
        return ScopedBookings(scope)
            .Where(t => t.IsActive && t.TotalAmountPaid != null && t.ContractEndDate != null
                        && t.ContractEndDate >= today && t.ContractEndDate < limit);
    }

    private IQueryable<Domain.Entities.TenancyAgreement> ScopedBookings(ManagerDataScope scope) =>
        _db.TenancyAgreements
            .AsNoTracking()
            .Where(tenancy => tenancy.User != null && tenancy.Property != null && tenancy.Unit != null)
            .Where(tenancy => scope.OwnerManagerId == null || tenancy.Property!.OwnerManagerId == scope.OwnerManagerId);

    private IQueryable<Domain.Entities.MaintenanceRequest> ScopedMaintenance(ManagerDataScope scope) =>
        _db.MaintenanceRequests
            .AsNoTracking()
            .Where(request => scope.OwnerManagerId == null || request.Property!.OwnerManagerId == scope.OwnerManagerId);

    private IQueryable<PaymentActivityRow> ScopedPayments(ManagerDataScope scope) =>
        from payment in _db.Payments.AsNoTracking()
        join unit in _db.Units.AsNoTracking() on payment.UnitId equals unit.Id
        join property in _db.Properties.AsNoTracking() on unit.PropertyId equals property.Id
        join user in _db.Users.AsNoTracking() on payment.TenantId equals user.TenantId into users
        from user in users.DefaultIfEmpty()
        where scope.OwnerManagerId == null || property.OwnerManagerId == scope.OwnerManagerId
        select new PaymentActivityRow
        {
            Id = payment.Id,
            Amount = payment.Amount,
            Currency = payment.Currency,
            Status = payment.Status,
            FirstName = user != null ? user.FirstName : "",
            LastName = user != null ? user.LastName : "",
            PropertyName = property.Name,
            OccurredAt = payment.PaidAt ?? payment.CreatedAt
        };

    private sealed class PaymentActivityRow
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public PaymentStatus Status { get; set; }
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public DateTime OccurredAt { get; set; }
    }

    private static string BookingStatusFor(bool isActive, bool hasPaid, DateTime start, DateTime? end, DateTime now)
    {
        if (!isActive || !hasPaid) return BookingStatus.Pending;
        if (end != null && end.Value.Date < now.Date) return BookingStatus.Ended;
        return start <= now ? BookingStatus.CheckedIn : BookingStatus.Confirmed;
    }
}
