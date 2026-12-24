using CampusHostels.API.API.Extensions;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ManagersController : ControllerBase
{
    private readonly IManagerService _managerService;
    private readonly IAuthAuditService _authAuditService;

    public ManagersController(IManagerService managerService, IAuthAuditService authAuditService)
    {
        _managerService = managerService;
        _authAuditService = authAuditService;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] ManagerLoginDto dto, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _managerService.LoginAsync(dto);
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Manager,
                    response.ManagerId,
                    dto.Username,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Success,
                    AuthAuditMethod.Password),
                cancellationToken);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Manager,
                    null,
                    dto.Username,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Failure,
                    AuthAuditMethod.Password,
                    "invalid_credentials_or_account"),
                cancellationToken);
            return Unauthorized(new { error = ex.Message });
        }
    }

    /// <summary>Records a manager logout request when a bearer session was supplied.</summary>
    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return NoContent();
        }

        var actorType = AuthAuditActorType.Manager;
        Guid? actorId = null;
        var outcome = AuthAuditOutcome.Failure;
        var failureCode = "invalid_or_wrong_session";
        var loginIdentifier = User.FindFirst(ClaimTypes.Email)?.Value;

        if (User.Identity?.IsAuthenticated == true &&
            User.HasClaim("scope", "manager") &&
            Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            actorType = AuthAuditActorType.Manager;
            actorId = managerId;
            outcome = AuthAuditOutcome.Success;
            failureCode = null;
        }
        else if (User.Identity?.IsAuthenticated == true &&
                 !User.HasClaim("scope", "manager") &&
                 User.TryGetTenantId(out var tenantId))
        {
            actorType = AuthAuditActorType.Customer;
            actorId = tenantId;
        }

        await _authAuditService.RecordAsync(
            HttpContext.CreateAuthAuditRecord(
                actorType,
                actorId,
                loginIdentifier,
                AuthAuditAction.Logout,
                outcome,
                AuthAuditMethod.BearerToken,
                failureCode),
            cancellationToken);

        return NoContent();
    }

    [Authorize(Policy = "RequireManagerSession")]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var managerIdClaim = User.FindFirst("managerId")?.Value;
        if (!Guid.TryParse(managerIdClaim, out var managerId)) return Unauthorized();

        var profile = await _managerService.GetCurrentManagerAsync(managerId);
        if (profile == null) return NotFound();
        return Ok(profile);
    }

    [Authorize(Policy = "RequireManagerSession")]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ManagerChangePasswordDto dto)
    {
        var managerIdClaim = User.FindFirst("managerId")?.Value;
        if (!Guid.TryParse(managerIdClaim, out var managerId)) return Unauthorized();

        try
        {
            var (token, expires) = await _managerService.ChangePasswordAsync(managerId, dto);
            return Ok(new { message = "Password updated successfully.", token, expires });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { error = ex.Message });
        }
    }

    [Authorize(Policy = "RequireManager")]
    [HttpGet("{managerId:guid}/functions")]
    public async Task<IActionResult> GetFunctions(Guid managerId)
    {
        try
        {
            return Ok(await _managerService.GetFunctionsAsync(managerId));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [Authorize(Policy = "RequireSuperManager")]
    [HttpPut("{managerId:guid}/functions")]
    public async Task<IActionResult> SetFunctions(Guid managerId, [FromBody] ManagerFunctionsUpdateDto dto)
    {
        try
        {
            var profile = await _managerService.SetFunctionsAsync(managerId, dto.Functions);
            return Ok(profile);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    // Deliberately not a public "register" endpoint — Manager accounts are never self-service.
    // Only an existing Super Manager can create new manager accounts.
    [Authorize(Policy = "RequireSuperManager")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ManagerCreateDto dto)
    {
        try
        {
            var profile = await _managerService.CreateManagerAsync(dto);
            return CreatedAtAction(nameof(Me), profile);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [Authorize(Policy = "RequireManager")]
    [HttpGet("owner-options")]
    public async Task<IActionResult> GetOwnerOptions()
    {
        var managerIdClaim = User.FindFirst("managerId")?.Value;
        if (!Guid.TryParse(managerIdClaim, out var managerId)) return Unauthorized();
        if (!await _managerService.CanManagePropertiesAsync(managerId)) return Forbid();

        return Ok(await _managerService.GetActiveManagerOwnerOptionsAsync());
    }

    [Authorize(Policy = "RequireSuperManager")]
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var managers = await _managerService.GetAllManagersAsync();
        return Ok(managers);
    }

    [Authorize(Policy = "RequireSuperManager")]
    [HttpPut("{managerId:guid}")]
    public async Task<IActionResult> Update(Guid managerId, [FromBody] ManagerUpdateDto dto)
    {
        try
        {
            var profile = await _managerService.UpdateManagerAsync(managerId, dto);
            return Ok(profile);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }
}
