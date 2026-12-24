using CampusHostels.API.API.Extensions;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.RequireManager)]
[Route("api/auth-audit")]
public sealed class AuthAuditController(
    IAuthAuditService auditService,
    IManagerService managerService) : ControllerBase
{
    /// <summary>Returns paginated customer login and logout events.</summary>
    [HttpGet("customers")]
    [ProducesResponseType(typeof(AuthAuditPageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> GetCustomerEvents(
        [FromQuery] string? action,
        [FromQuery] string? outcome,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        return GetEventsAsync(AuthAuditActorType.Customer, action, outcome, page, pageSize, cancellationToken);
    }

    /// <summary>Returns paginated manager login and logout events.</summary>
    [HttpGet("managers")]
    [ProducesResponseType(typeof(AuthAuditPageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> GetManagerEvents(
        [FromQuery] string? action,
        [FromQuery] string? outcome,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        return GetEventsAsync(AuthAuditActorType.Manager, action, outcome, page, pageSize, cancellationToken);
    }

    private async Task<IActionResult> GetEventsAsync(
        AuthAuditActorType actorType,
        string? action,
        string? outcome,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            return Unauthorized();
        }

        if (!await managerService.CanViewAuthAuditAsync(managerId, cancellationToken))
        {
            return Forbid();
        }

        if (page < 1 || pageSize is < 1 or > 100)
        {
            return BadRequest(new { error = "Page must be positive and pageSize must be between 1 and 100." });
        }

        if (!TryParseFilter(action, out AuthAuditAction? parsedAction))
        {
            return BadRequest(new { error = "Action must be Login or Logout." });
        }

        if (!TryParseFilter(outcome, out AuthAuditOutcome? parsedOutcome))
        {
            return BadRequest(new { error = "Outcome must be Success or Failure." });
        }

        var events = await auditService.GetEventsAsync(
            actorType,
            parsedAction,
            parsedOutcome,
            page,
            pageSize,
            cancellationToken);
        return Ok(events);
    }

    private static bool TryParseFilter<TEnum>(string? value, out TEnum? parsed)
        where TEnum : struct, Enum
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!Enum.TryParse<TEnum>(value, ignoreCase: true, out var result) || !Enum.IsDefined(result))
        {
            return false;
        }

        parsed = result;
        return true;
    }
}
