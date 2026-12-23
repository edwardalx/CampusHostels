using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class MaintenanceService : IMaintenanceService
{
    private const int MaxOpenRequestsPerTenant = 10;
    private const int MyRequestsLimit = 50;

    private readonly ApplicationDbContext _db;
    private readonly IManagerActivityNotifier _notifier;

    public MaintenanceService(ApplicationDbContext db, IManagerActivityNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    public async Task<IReadOnlyList<MaintenanceTenancyOptionDto>> GetMyTenanciesAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var today = now.Date;
        return await _db.TenancyAgreements
            .AsNoTracking()
            .Where(tenancy => tenancy.TenantId == tenantId
                && tenancy.IsActive
                && tenancy.TotalAmountPaid != null
                && tenancy.ContractStartDate <= now
                && (tenancy.ContractEndDate == null || tenancy.ContractEndDate >= today))
            .OrderByDescending(tenancy => tenancy.ContractStartDate)
            .Select(tenancy => new MaintenanceTenancyOptionDto
            {
                TenancyAgreementId = tenancy.Id,
                PropertyName = tenancy.Property!.Name,
                RoomNumber = tenancy.Unit!.RoomNumber
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<MaintenanceCreateResult> CreateAsync(
        Guid tenantId,
        MaintenanceCreateDto dto,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var today = now.Date;
        var tenancy = await _db.TenancyAgreements
            .AsNoTracking()
            .Where(item => item.Id == dto.TenancyAgreementId
                && item.TenantId == tenantId
                && item.IsActive
                && item.TotalAmountPaid != null
                && item.ContractStartDate <= now
                && (item.ContractEndDate == null || item.ContractEndDate >= today))
            .Select(item => new { item.Id, item.PropertyId, item.UnitId })
            .FirstOrDefaultAsync(cancellationToken);

        if (tenancy is null)
        {
            return new MaintenanceCreateResult(MaintenanceCreateOutcome.TenancyUnavailable);
        }

        var openCount = await _db.MaintenanceRequests.CountAsync(
            request => request.TenantId == tenantId && request.Status != MaintenanceStatus.Resolved,
            cancellationToken);
        if (openCount >= MaxOpenRequestsPerTenant)
        {
            return new MaintenanceCreateResult(
                MaintenanceCreateOutcome.OpenRequestLimitReached,
                Limit: MaxOpenRequestsPerTenant);
        }

        var request = new MaintenanceRequest
        {
            TenantId = tenantId,
            TenancyAgreementId = tenancy.Id,
            PropertyId = tenancy.PropertyId,
            UnitId = tenancy.UnitId,
            Category = dto.Category,
            Title = dto.Title.Trim(),
            Description = dto.Description.Trim()
        };

        _db.MaintenanceRequests.Add(request);
        await _db.SaveChangesAsync(cancellationToken);
        _notifier.Notify(request.PropertyId, "New maintenance request", $"Category: {request.Category}", "/manager/maintenance");

        return new MaintenanceCreateResult(MaintenanceCreateOutcome.Created, request.Id, request.Status);
    }

    public async Task<IReadOnlyList<MyMaintenanceRequestDto>> GetMineAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return await _db.MaintenanceRequests
            .AsNoTracking()
            .Where(request => request.TenantId == tenantId)
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(MyRequestsLimit)
            .Select(request => new MyMaintenanceRequestDto
            {
                Id = request.Id,
                PropertyName = request.Property!.Name,
                RoomNumber = request.Unit!.RoomNumber,
                Category = request.Category.ToString(),
                Title = request.Title,
                Description = request.Description,
                Status = request.Status.ToString(),
                CreatedAt = request.CreatedAt,
                ResolvedAt = request.ResolvedAt
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<ManagedMaintenanceResponseDto> GetManagedAsync(
        ManagerDataScope scope,
        MaintenanceStatus? status,
        bool ascending,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var scoped = ScopedRequests(scope);
        var open = await scoped.CountAsync(request => request.Status == MaintenanceStatus.Open, cancellationToken);
        var inProgress = await scoped.CountAsync(request => request.Status == MaintenanceStatus.InProgress, cancellationToken);
        var resolved = await scoped.CountAsync(request => request.Status == MaintenanceStatus.Resolved, cancellationToken);

        var filtered = status is null ? scoped : scoped.Where(request => request.Status == status);
        var totalCount = status switch
        {
            MaintenanceStatus.Open => open,
            MaintenanceStatus.InProgress => inProgress,
            MaintenanceStatus.Resolved => resolved,
            _ => open + inProgress + resolved
        };

        var ordered = ascending
            ? filtered.OrderBy(request => request.CreatedAt).ThenBy(request => request.Id)
            : filtered.OrderByDescending(request => request.CreatedAt).ThenByDescending(request => request.Id);

        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(request => new ManagedMaintenanceRequestDto
            {
                Id = request.Id,
                PropertyId = request.PropertyId,
                OwnerManagerId = request.Property!.OwnerManagerId,
                PropertyName = request.Property.Name,
                RoomNumber = request.Unit!.RoomNumber,
                TenantName = request.User != null ? (request.User.FirstName + " " + request.User.LastName).Trim() : "",
                PhoneNumber = request.User != null ? request.User.PhoneNumber : "",
                Email = request.User != null ? request.User.Email : "",
                Category = request.Category.ToString(),
                Title = request.Title,
                Description = request.Description,
                Status = request.Status.ToString(),
                CreatedAt = request.CreatedAt,
                UpdatedAt = request.UpdatedAt,
                ResolvedAt = request.ResolvedAt
            })
            .ToListAsync(cancellationToken);

        return new ManagedMaintenanceResponseDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            Summary = new MaintenanceSummaryDto { Open = open, InProgress = inProgress, Resolved = resolved }
        };
    }

    public async Task<MaintenanceStatusUpdateResult?> UpdateStatusAsync(
        ManagerDataScope scope,
        int requestId,
        MaintenanceStatus status,
        CancellationToken cancellationToken)
    {
        var request = await ScopedRequests(scope)
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        request.Status = status;
        request.UpdatedAt = now;
        request.ResolvedAt = status == MaintenanceStatus.Resolved ? now : null;
        await _db.SaveChangesAsync(cancellationToken);

        return new MaintenanceStatusUpdateResult(request.Id, request.Status.ToString(), request.UpdatedAt.Value);
    }

    private IQueryable<MaintenanceRequest> ScopedRequests(ManagerDataScope scope) =>
        _db.MaintenanceRequests
            .Where(request => scope.OwnerManagerId == null || request.Property!.OwnerManagerId == scope.OwnerManagerId);
}
