using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TenantsController : ControllerBase
{
    private readonly IManagerService _managerService;
    private readonly IManagedTenantsService _tenants;

    public TenantsController(IManagerService managerService, IManagedTenantsService tenants)
    {
        _managerService = managerService;
        _tenants = tenants;
    }

    /// <summary>
    /// Lists tenants (one row per tenancy). Super managers see every tenant and may filter by
    /// property owner; other managers see only tenants in properties they own.
    /// </summary>
    /// <param name="ownerId">Super managers only: restrict to properties owned by this manager.</param>
    /// <param name="sortBy">"name" (default) or "startDate".</param>
    /// <param name="sortDir">"asc" (default) or "desc".</param>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Rows per page (default 25, max 100).</param>
    [Authorize(Policy = "RequireManager")]
    [HttpGet]
    public async Task<IActionResult> GetManaged(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDir = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            return Unauthorized();
        }

        if (!await _managerService.CanManageUsersAsync(managerId))
        {
            return Forbid();
        }

        if (page < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        var sortByStartDate = false;
        if (sortBy is not null)
        {
            if (sortBy.Equals("startDate", StringComparison.OrdinalIgnoreCase)) sortByStartDate = true;
            else if (!sortBy.Equals("name", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { error = "sortBy must be 'name' or 'startDate'." });
            }
        }

        var descending = false;
        if (sortDir is not null)
        {
            if (sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase)) descending = true;
            else if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { error = "sortDir must be 'asc' or 'desc'." });
            }
        }

        var isSuperManager = User.HasClaim("managerTier", "Super");
        if (ownerId.HasValue && !isSuperManager)
        {
            return Forbid();
        }

        var scope = new ManagerDataScope(managerId, isSuperManager, ownerId);
        var result = await _tenants.GetManagedAsync(scope, sortByStartDate, descending, page, pageSize, cancellationToken);
        return Ok(result);
    }
}
