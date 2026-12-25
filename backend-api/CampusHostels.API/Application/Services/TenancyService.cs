using AutoMapper;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Repositories;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Threading;
using System.Threading.Tasks;

namespace CampusHostels.API.Application.Services;

public class TenancyService : ITenancyService
{
    private readonly ApplicationDbContext _db;
    private readonly ITenancyRepository _repo;
    private readonly IUnitRepository _unitRepo;
    private readonly ILogger<TenancyService> _logger;
    private readonly IMapper _mapper;
    private readonly IManagerActivityNotifier _notifier;

    public TenancyService(ITenancyRepository repo, IMapper mapper, ApplicationDbContext db, IUnitRepository unitRepo, ILogger<TenancyService> logger, IManagerActivityNotifier notifier)
    {
        _notifier = notifier;
        _repo = repo;
        _mapper = mapper;
        _unitRepo = unitRepo;
        _logger = logger;
        _db = db;
    }

    public async Task<TenancyAgreement> CreateAsync(TenancyCreateDto dto, Guid tenantId)
    {
        var entity = _mapper.Map<TenancyAgreement>(dto);
        // Assuming you have a repository/service to get unit details
        var unit = await _unitRepo.GetByIdAsync(dto.UnitId);
        var maxNoOfTenants = unit?.MaxNoOfPeople ?? 0;

        var tenancies = await _repo.GetActiveTenanciesByUnitAsync(dto.PropertyId,dto.UnitId);
        var activeTenants = tenancies.Count(t => t.ContractEndDate >= DateTime.UtcNow && t.TotalAmountPaid != null);
        _logger.LogDebug(
            "Unit {UnitId} has {ActiveTenants} active tenants of {MaxTenants} max while creating tenancy for property {PropertyId}.",
            dto.UnitId, activeTenants, maxNoOfTenants, dto.PropertyId);
        if (activeTenants >= maxNoOfTenants)
        {
            throw new ArgumentException($"Room is full");
        }

        entity.TenantId = tenantId;
        entity.ComputeContractEndDate();

        var created = await _repo.AddAsync(entity);
        await _repo.SaveChangesAsync();

        _notifier.Notify(dto.PropertyId, "New booking", $"A new booking was made for room {unit?.RoomNumber ?? "-"}.", "/manager/reports");

        return created;
    }

    public async Task<TenancyDetailsDto?> GetByIdAsync(int id)
    {
        var tenancy = await _repo.GetByIdAsync(id);
        if (tenancy == null) return null;

        var dto = new TenancyDetailsDto
        {
            Id = tenancy.Id,
            TotalAmountPaid = tenancy.TotalAmountPaid ?? 0m,
            Payments = tenancy.Payments.Select(p => new PaymentDto
            {
                Id = p.Id,
                Amount = p.Amount,
                Reference = p.Reference,
                PaidAt = p.PaidAt,
                Status = p.Status.ToString(),
                Channel = p.Channel,
                Currency = p.Currency
            }).ToList(),
            Unit = tenancy.Unit != null ? new UnitDto
            {
                Id = tenancy.Unit.Id,
                Cost = tenancy.Unit.Cost
            } : null,
            Property = tenancy.Property != null ? new PropertyDto
            {
                Id = tenancy.Property.Id,
                Name = tenancy.Property.Name,
                Location = tenancy.Property.Location
            } : null
        };

        return dto;
    }

    public async Task<List<PaidTenancyDto>> GetPaidTenancyAsync(Guid tenantId)
    {
        var tenancies = await _repo.GetPaidTenancyAsync(tenantId);
        if (tenancies == null || !tenancies.Any()) return [];

        var dtos = tenancies.Select(tenancy => new PaidTenancyDto
        {
            Id = tenancy.Id,
            ContractStartDate = tenancy.ContractStartDate,
            ContractDurationMonths = tenancy.ContractDurationMonths,
            ContractEndDate = tenancy.ContractEndDate,
            TenantId = tenancy.TenantId,
            PropertyId = tenancy.PropertyId,
            UnitId = tenancy.UnitId,
            PropertyName = tenancy.Property?.Name,
            UnitName = tenancy.Unit?.RoomNumber,
            Cost = tenancy.Unit?.Cost ?? 0m,
            FirstName = tenancy.User!.FirstName,
            LastName = tenancy.User!.LastName,
            PhoneNumber = tenancy.User!.PhoneNumber,
            Email = tenancy.User!.Email,
            TotalAmountPaid = tenancy.TotalAmountPaid ?? 0m,
            DaysLeft = Math.Round((tenancy.ContractEndDate - DateTime.UtcNow.Date)?.TotalDays ?? 0)
        }).ToList();

        return dtos;
    }

    public Task<bool> TenantOwnsTenancyAsync(int tenancyId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return _db.TenancyAgreements
            .AsNoTracking()
            .AnyAsync(tenancy => tenancy.Id == tenancyId && tenancy.TenantId == tenantId, cancellationToken);
    }

}
