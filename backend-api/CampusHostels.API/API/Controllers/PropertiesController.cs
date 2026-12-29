using AutoMapper;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PropertiesController : ControllerBase
{
    private readonly IPropertyRepository _repo;
    private readonly IMapper _mapper;
    private readonly IManagerService _managerService;
    private readonly IManagedPropertiesService _managedPropertiesService;

    public PropertiesController(
        IPropertyRepository repo,
        IMapper mapper,
        IManagerService managerService,
        IManagedPropertiesService managedPropertiesService)
    {
        _repo = repo;
        _mapper = mapper;
        _managerService = managerService;
        _managedPropertiesService = managedPropertiesService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 8,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        if (page.HasValue)
        {
            var totalCount = await _repo.CountAsync(cancellationToken);
            var pagedProperties = await _repo.GetPageAsync((page.Value - 1) * pageSize, pageSize, cancellationToken);
            return Ok(new PagedPropertiesResponseDto
            {
                Items = pagedProperties.Select(property => _mapper.Map<PropertyDto>(property)).ToList(),
                Page = page.Value,
                PageSize = pageSize,
                TotalCount = totalCount
            });
        }

        var items = await _repo.GetAllAsync();
        var dtos = items.Select(p => _mapper.Map<PropertyDto>(p));
        return Ok(dtos);
    }

    /// <summary>
    /// Properties for the signed-in manager. Without <paramref name="page"/> the full list is
    /// returned as an array (the dashboard and unit form need every property); with it, a single
    /// page is returned as { items, page, pageSize, totalCount, totalPages }.
    /// </summary>
    [Authorize(Policy = "RequireManager")]
    [HttpGet("managed")]
    public async Task<IActionResult> GetManaged(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] string? sortOccupancy = null,
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            return Unauthorized();
        }

        if (!await _managerService.CanManagePropertiesAsync(managerId))
        {
            return Forbid();
        }

        var isSuperManager = User.HasClaim("managerTier", "Super");
        if (sortOccupancy is not null
            && !sortOccupancy.Equals("asc", StringComparison.OrdinalIgnoreCase)
            && !sortOccupancy.Equals("desc", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "sortOccupancy must be 'asc' or 'desc'." });
        }

        var properties = (await _managedPropertiesService.GetManagedAsync(
            isSuperManager ? null : managerId,
            cancellationToken)).ToList();

        // Owner filtering is a super-manager feature; other managers only ever see their own properties.
        if (ownerId.HasValue)
        {
            if (!isSuperManager) return Forbid();
            properties = properties.Where(property => property.OwnerManagerId == ownerId.Value).ToList();
        }

        var dtos = properties.AsEnumerable();

        if (sortOccupancy is not null)
        {
            dtos = sortOccupancy.Equals("asc", StringComparison.OrdinalIgnoreCase)
                ? dtos.OrderBy(dto => dto.OccupancyPercentage).ThenBy(dto => dto.Name)
                : dtos.OrderByDescending(dto => dto.OccupancyPercentage).ThenBy(dto => dto.Name);
        }

        var all = dtos.ToList();
        if (page is null)
        {
            return Ok(all);
        }

        // Sorting by occupancy needs every property's occupancy, so the page is cut after sorting.
        return Ok(new ManagedPropertiesResponseDto
        {
            Items = all.Skip((page.Value - 1) * pageSize).Take(pageSize).ToList(),
            Page = page.Value,
            PageSize = pageSize,
            TotalCount = all.Count
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _repo.GetByIdAsync(id);
        if (item == null) return NotFound();
        return Ok(_mapper.Map<PropertyDto>(item));
    }

    [Authorize(Policy = "RequireManager")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] PropertyCreateDto dto)
    {
        var currentManagerId = User.FindFirst("managerId")?.Value;
        if (!Guid.TryParse(currentManagerId, out var creatorManagerId) || dto.OwnerManagerId is not Guid ownerManagerId)
        {
            return BadRequest(new { error = "A valid property owner is required." });
        }

        var canAssignAnotherOwner = await _managerService.CanManagePropertiesAsync(creatorManagerId);
        if (!canAssignAnotherOwner && ownerManagerId != creatorManagerId)
        {
            return Forbid();
        }

        if (!await _managerService.IsActiveManagerAsync(ownerManagerId))
        {
            return BadRequest(new { error = "The selected property owner is not an active manager." });
        }

        if (!PropertyContactNormalizer.TryNormalize(dto.ContactPhone, out var contactPhone))
        {
            return BadRequest(new { error = "Enter a valid mobile number, e.g. 024 123 4567 or +233241234567." });
        }
        if (!PropertyContactNormalizer.TryNormalize(dto.WhatsAppNumber, out var whatsAppNumber))
        {
            return BadRequest(new { error = "Enter a valid WhatsApp number, e.g. 024 123 4567 or +233241234567." });
        }

        var entity = _mapper.Map<Domain.Entities.Property>(dto);
        entity.ContactPhone = contactPhone;
        entity.WhatsAppNumber = whatsAppNumber;
        var imageUrls = ImageUrlSanitizer.Clean(dto.ImageUrls);
        foreach (var url in imageUrls)
        {
            entity.Images.Add(new Domain.Entities.Image { PhotoUrl = url });
        }
        // The single ImageUrl is the cover/thumbnail: keep it in step with the first image.
        entity.ImageUrl = imageUrls.FirstOrDefault() ?? entity.ImageUrl;
        await _repo.AddAsync(entity);
        await _repo.SaveChangesAsync();
        var read = _mapper.Map<PropertyDto>(entity);
        return CreatedAtAction(nameof(Get), new { id = read.Id }, read);
    }

    /// <summary>
    /// Edits a property's details, including the public mobile and WhatsApp numbers. Super managers can edit
    /// any property; other managers with the ManageProperties function can edit only the ones they own.
    /// </summary>
    [Authorize(Policy = "RequireManager")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] PropertyUpdateDto dto)
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            return Unauthorized();
        }

        if (!await _managerService.CanManagePropertiesAsync(managerId))
        {
            return Forbid();
        }

        var property = await _repo.GetByIdAsync(id);
        if (property is null) return NotFound();

        var isSuperManager = User.HasClaim("managerTier", "Super");
        if (!isSuperManager && property.OwnerManagerId != managerId)
        {
            return Forbid();
        }

        var name = dto.Name?.Trim() ?? string.Empty;
        var location = dto.Location?.Trim() ?? string.Empty;
        if (name.Length == 0 || location.Length == 0)
        {
            return BadRequest(new { error = "Name and location are required." });
        }
        if (dto.NoOfFloors is < 0 || dto.StartingPrice is < 0)
        {
            return BadRequest(new { error = "Floors and starting price cannot be negative." });
        }
        if (!PropertyContactNormalizer.TryNormalize(dto.ContactPhone, out var contactPhone))
        {
            return BadRequest(new { error = "Enter a valid mobile number, e.g. 024 123 4567 or +233241234567." });
        }
        if (!PropertyContactNormalizer.TryNormalize(dto.WhatsAppNumber, out var whatsAppNumber))
        {
            return BadRequest(new { error = "Enter a valid WhatsApp number, e.g. 024 123 4567 or +233241234567." });
        }

        var allProperties = await _repo.GetAllAsync();
        if (allProperties.Any(other => other.Id != id && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return Conflict(new { error = "Another property already uses that name." });
        }

        property.Name = name;
        property.Location = location;
        property.NoOfFloors = dto.NoOfFloors;
        property.StartingPrice = dto.StartingPrice;
        property.ContactPhone = contactPhone;
        property.WhatsAppNumber = whatsAppNumber;
        await _repo.SaveChangesAsync();

        return Ok(_mapper.Map<PropertyDto>(property));
    }
}
