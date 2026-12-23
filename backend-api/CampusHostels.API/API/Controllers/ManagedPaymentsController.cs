using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/Payments")]
public class ManagedPaymentsController : ControllerBase
{
    private readonly IManagedPaymentsService _payments;

    public ManagedPaymentsController(IManagedPaymentsService payments)
    {
        _payments = payments;
    }

    /// <summary>
    /// Lists payments for the signed-in manager. Super managers see every payment and may filter
    /// by property owner; other managers see only payments for properties they own.
    /// </summary>
    /// <param name="ownerId">Super managers only: restrict to properties owned by this manager.</param>
    /// <param name="search">Case-insensitive match on tenant name or email. Narrows the list only, not the summary.</param>
    /// <param name="sortBy">"date" (default), "amount" or "name" (tenant name).</param>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Rows per page (default 25, max 100).</param>
    /// <param name="sortDir">"asc" or "desc" (default for date and amount is desc; name is asc).</param>
    [Authorize(Policy = "RequireManager")]
    [HttpGet("managed")]
    public async Task<IActionResult> GetManaged(
        [FromQuery] Guid? ownerId = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDir = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            return Unauthorized();
        }

        if (page < 1 || pageSize < 1 || pageSize > Paging.MaxPageSize)
        {
            return BadRequest(new { error = $"page must be at least 1 and pageSize between 1 and {Paging.MaxPageSize}." });
        }

        var sortKey = (sortBy ?? "date").ToLowerInvariant();
        if (sortKey is not ("date" or "amount" or "name"))
        {
            return BadRequest(new { error = "sortBy must be 'date', 'amount' or 'name'." });
        }

        if (sortDir is not null && !sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase)
            && !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "sortDir must be 'asc' or 'desc'." });
        }

        var isSuperManager = User.HasClaim("managerTier", "Super");
        if (ownerId.HasValue && !isSuperManager)
        {
            return Forbid();
        }

        var descending = sortDir is null
            ? sortKey != "name"
            : sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var scope = new ManagerDataScope(managerId, isSuperManager, ownerId);
        var result = await _payments.GetManagedAsync(scope, sortKey, descending, search, page, pageSize, cancellationToken);
        return Ok(result);
    }
}
