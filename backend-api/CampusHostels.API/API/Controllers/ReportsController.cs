using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

/// <summary>
/// Recent bookings and activity for the Reports page. Super managers see everything and may
/// filter by property owner; other managers see only properties they own.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "RequireManager")]
public class ReportsController : ControllerBase
{
    private const int DefaultBookingsPageSize = 5;
    private const int DefaultActivityPageSize = 5;
    private const int MaxActivityWindow = 1000;

    private readonly IReportsService _reports;

    public ReportsController(IReportsService reports)
    {
        _reports = reports;
    }

    /// <summary>Bookings (tenancy agreements), newest booking first.</summary>
    [HttpGet("recent-bookings")]
    public async Task<IActionResult> GetRecentBookings(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultBookingsPageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        if (!TryGetScope(ownerId, out var scope, out var denied))
        {
            return denied!;
        }

        return Ok(await _reports.GetRecentBookingsAsync(scope!, page, pageSize, cancellationToken));
    }

    /// <summary>
    /// Latest bookings, payments and maintenance requests together, newest first, paged.
    /// </summary>
    [HttpGet("recent-activity")]
    public async Task<IActionResult> GetRecentActivity(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultActivityPageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        if ((long)page * pageSize > MaxActivityWindow)
        {
            return BadRequest(new { error = $"Only the most recent {MaxActivityWindow} updates can be paged through." });
        }

        if (!TryGetScope(ownerId, out var scope, out var denied))
        {
            return denied!;
        }

        return Ok(await _reports.GetRecentActivityAsync(scope!, page, pageSize, cancellationToken));
    }

    /// <summary>
    /// Active tenancies ending within <paramref name="withinDays"/> days, soonest first, with a colour-coding
    /// severity (Critical 7 days or fewer, Warning up to 30, Notice up to 90) and which reminders were emailed.
    /// </summary>
    [HttpGet("expiring-tenancies")]
    public async Task<IActionResult> GetExpiringTenancies(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] int withinDays = 90,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        if (withinDays is < 1 or > 365)
        {
            return BadRequest(new { error = "withinDays must be between 1 and 365." });
        }

        if (!TryGetScope(ownerId, out var scope, out var denied))
        {
            return denied!;
        }

        return Ok(await _reports.GetExpiringTenanciesAsync(scope!, withinDays, page, pageSize, cancellationToken));
    }

    /// <summary>
    /// Counts for the in-app alert badges: activity after <paramref name="since"/> and maintenance requests still open.
    /// </summary>
    [HttpGet("alerts")]
    public async Task<IActionResult> GetAlerts(
        [FromQuery] DateTime? since = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetScope(null, out var scope, out var denied))
        {
            return denied!;
        }

        return Ok(await _reports.GetAlertsAsync(scope!, since, cancellationToken));
    }

    private bool TryGetScope(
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
