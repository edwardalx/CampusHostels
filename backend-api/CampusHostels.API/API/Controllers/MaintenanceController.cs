using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MaintenanceController : ControllerBase
{
    private const int MaxOpenRequestsPerTenant = 10;

    private readonly IMaintenanceService _maintenance;

    public MaintenanceController(IMaintenanceService maintenance)
    {
        _maintenance = maintenance;
    }

    /// <summary>Tenancies the signed-in tenant can currently raise a request against.</summary>
    [Authorize]
    [HttpGet("my-tenancies")]
    public async Task<IActionResult> GetMyTenancies(CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId)) return Unauthorized();
        return Ok(await _maintenance.GetMyTenanciesAsync(tenantId, cancellationToken));
    }

    /// <summary>Raise a maintenance concern against one of the tenant's own current tenancies.</summary>
    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] MaintenanceCreateDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId)) return Unauthorized();

        var result = await _maintenance.CreateAsync(tenantId, dto, cancellationToken);
        if (result.Outcome == MaintenanceCreateOutcome.TenancyUnavailable)
        {
            return BadRequest(new { error = "Choose one of your current tenancies." });
        }

        if (result.Outcome == MaintenanceCreateOutcome.OpenRequestLimitReached)
        {
            return BadRequest(new { error = $"You already have {result.Limit} unresolved requests. Please wait for some to be resolved." });
        }

        if (result.Outcome != MaintenanceCreateOutcome.Created || result.RequestId is null || result.Status is null)
        {
            throw new InvalidOperationException("Maintenance service returned an invalid create result.");
        }

        return Created($"api/Maintenance/{result.RequestId}", new { id = result.RequestId, status = result.Status.ToString() });
    }

    /// <summary>The signed-in tenant's own requests, newest first.</summary>
    [Authorize]
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId)) return Unauthorized();
        return Ok(await _maintenance.GetMineAsync(tenantId, cancellationToken));
    }

    /// <summary>
    /// Requests for the signed-in manager. Super managers see all and may filter by owner; other
    /// managers see only requests for properties they own.
    /// </summary>
    /// <param name="status">Optional: Open, InProgress or Resolved.</param>
    /// <param name="sortDir">"desc" (default, newest first) or "asc".</param>
    [Authorize(Policy = "RequireManager")]
    [HttpGet("managed")]
    public async Task<IActionResult> GetManaged(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? sortDir = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        MaintenanceStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<MaintenanceStatus>(status, ignoreCase: true, out var parsed))
            {
                return BadRequest(new { error = "status must be 'Open', 'InProgress' or 'Resolved'." });
            }

            statusFilter = parsed;
        }

        if (sortDir is not null && !sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase)
            && !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "sortDir must be 'asc' or 'desc'." });
        }

        if (!TryGetManagerScope(ownerId, out var scope, out var denied)) return denied!;

        var ascending = sortDir is not null && sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase);
        var result = await _maintenance.GetManagedAsync(scope!, statusFilter, ascending, page, pageSize, cancellationToken);
        return Ok(result);
    }

    /// <summary>Move a request through Open, InProgress and Resolved.</summary>
    [Authorize(Policy = "RequireManager")]
    [HttpPut("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] MaintenanceStatusUpdateDto dto,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(dto.Status))
        {
            return BadRequest(new { error = "status must be 'Open', 'InProgress' or 'Resolved'." });
        }

        if (!TryGetManagerScope(null, out var scope, out var denied)) return denied!;

        var result = await _maintenance.UpdateStatusAsync(scope!, id, dto.Status, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    private bool TryGetTenantId(out Guid tenantId) =>
        Guid.TryParse(User.FindFirst("tenantId")?.Value, out tenantId);

    private bool TryGetManagerScope(
        Guid? requestedOwnerId,
        out ManagerDataScope? scope,
        out IActionResult? denied)
    {
        scope = null;
        denied = null;

        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            denied = Unauthorized();
            return false;
        }

        var isSuperManager = User.HasClaim("managerTier", "Super");
        if (requestedOwnerId.HasValue && !isSuperManager)
        {
            denied = Forbid();
            return false;
        }

        scope = new ManagerDataScope(managerId, isSuperManager, requestedOwnerId);
        return true;
    }
}
