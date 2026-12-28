using AutoMapper;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/properties/{propertyId:int}/[controller]")]  // Controller route has propertyId
public class UnitsController : ControllerBase
{
    private readonly IUnitRepository _repo;
    private readonly IPropertyRepository _propertyRepo;
    private readonly IMapper _mapper;

    public UnitsController(IUnitRepository repo, IPropertyRepository propertyRepo, IMapper mapper)
    {
        _repo = repo;
        _mapper = mapper;
        _propertyRepo = propertyRepo;
    }

    // GET api/properties/{propertyId}/units
    [HttpGet]
    public async Task<IActionResult> GetByProperty(
        int propertyId,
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
            var totalCount = await _repo.CountByPropertyIdAsync(propertyId, cancellationToken);
            var availableCount = await _repo.CountAvailableByPropertyIdAsync(propertyId, cancellationToken);
            var pageItems = await _repo.GetPageByPropertyIdAsync(
                propertyId,
                (page.Value - 1) * pageSize,
                pageSize,
                cancellationToken);
            return Ok(new PagedUnitsResponseDto
            {
                Items = pageItems.Select(unit => _mapper.Map<UnitDto>(unit)).ToList(),
                Page = page.Value,
                PageSize = pageSize,
                TotalCount = totalCount,
                AvailableCount = availableCount
            });
        }

        var items = await _repo.GetByPropertyIdAsync(propertyId);
        return Ok(items.Select(u => _mapper.Map<UnitDto>(u)));
    }

    // GET api/properties/{propertyId}/units/{unitId}
    [HttpGet("{unitId:int}")]  // Removed redundant propertyId here
    public async Task<IActionResult> Get(int propertyId, int unitId)
    {
        var item = await _repo.GetByIdAsync(unitId);
        var property = await _propertyRepo.GetByIdAsync(item!.PropertyId);
        if (item == null || item.PropertyId != propertyId) return NotFound();
        var unitDto = _mapper.Map<UnitDto>(item);
        unitDto.PropertyName = property?.Name; // Set property name in DTO
        return Ok(unitDto);
    }

    // POST api/properties/{propertyId}/units
    [HttpPost]
    [Microsoft.AspNetCore.Authorization.Authorize(Policy = "RequireManager")]
    public async Task<IActionResult> Create(int propertyId, [FromBody] UnitCreateDto dto)
    {
        // Validate DTO
        var validator = HttpContext.RequestServices.GetService<FluentValidation.IValidator<UnitCreateDto>>();
        if (validator != null)
        {
            var result = await validator.ValidateAsync(dto);
            if (!result.IsValid)
            {
                return BadRequest(result.Errors.Select(e => new { e.PropertyName, e.ErrorMessage }));
            }
        }

        var unit = _mapper.Map<Domain.Entities.Unit>(dto);
        unit.PropertyId = propertyId;
        var imageUrls = Application.Services.ImageUrlSanitizer.Clean(dto.ImageUrls);
        foreach (var url in imageUrls)
        {
            unit.Images.Add(new Domain.Entities.Image { PhotoUrl = url });
        }
        // Keep the single ImageUrl (used as the thumbnail/fallback) in sync with the first image.
        unit.ImageUrl = imageUrls.FirstOrDefault() ?? unit.ImageUrl;
        await _repo.AddAsync(unit);
        await _repo.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { propertyId = propertyId, unitId = unit.Id }, _mapper.Map<UnitDto>(unit));
    }
}
