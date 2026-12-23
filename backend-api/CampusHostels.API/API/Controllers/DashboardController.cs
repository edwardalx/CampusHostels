using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "RequireManager")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboard;

    public DashboardController(IDashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary(
        CancellationToken cancellationToken,
        [FromQuery] int[]? selectedPropertyIds = null,
        [FromQuery] Guid? ownerId = null)
    {
        if (!TryGetScope(ownerId, out var scope, out var denied))
        {
            return denied!;
        }

        var summary = await _dashboard.GetSummaryAsync(scope!, selectedPropertyIds, cancellationToken);
        if (summary is null)
        {
            return Forbid();
        }

        return Ok(summary);
    }

    [HttpGet("occupancy-trend")]
    public async Task<IActionResult> GetOccupancyTrend(
        [FromQuery] int[]? selectedPropertyIds,
        CancellationToken cancellationToken,
        [FromQuery] Guid? ownerId = null)
    {
        if (!TryGetScope(ownerId, out var scope, out var denied))
        {
            return denied!;
        }

        var trend = await _dashboard.GetOccupancyTrendAsync(scope!, selectedPropertyIds, cancellationToken);
        return trend is null ? Forbid() : Ok(trend);
    }

    private bool TryGetScope(
        Guid? requestedOwnerId,
        out ManagerDataScope? scope,
        out ActionResult? denied)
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
