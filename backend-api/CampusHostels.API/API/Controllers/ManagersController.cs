using CampusHostels.API.API.Extensions;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ManagersController : ControllerBase
{
    private readonly IManagerService _managerService;
    private readonly IAuthAuditService _authAuditService;
    private readonly IEmailSender _emailSender;
    private readonly IConfiguration _config;

    public ManagersController(
        IManagerService managerService,
        IAuthAuditService authAuditService,
        IEmailSender emailSender,
        IConfiguration config)
    {
        _managerService = managerService;
        _authAuditService = authAuditService;
        _emailSender = emailSender;
        _config = config;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] ManagerLoginDto dto, CancellationToken cancellationToken)
    {
        var (latitude, longitude) = AuthAuditRecordExtensions.NormalizeCoordinates(dto.Latitude, dto.Longitude);
        var attemptedIdentifier = dto.Username?.Trim().ToLowerInvariant();

        try
        {
            var response = await _managerService.LoginAsync(dto);
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Manager,
                    response.ManagerId,
                    response.Username,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Success,
                    AuthAuditMethod.Password,
                    latitude: latitude,
                    longitude: longitude),
                cancellationToken);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Manager,
                    null,
                    attemptedIdentifier,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Failure,
                    AuthAuditMethod.Password,
                    "invalid_credentials_or_account",
                    latitude,
                    longitude),
                cancellationToken);
            return Unauthorized(new { error = ex.Message });
        }
    }

    /// <summary>Records a manager logout request when a bearer session was supplied.</summary>
    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LogoutAuditDto? dto,
        CancellationToken cancellationToken)
    {
        if (!Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return NoContent();
        }

        var (latitude, longitude) = AuthAuditRecordExtensions.NormalizeCoordinates(dto?.Latitude, dto?.Longitude);
        var actorType = AuthAuditActorType.Manager;
        Guid? actorId = null;
        var outcome = AuthAuditOutcome.Failure;
        var failureCode = "invalid_or_wrong_session";
        var loginIdentifier = User.GetAuditLoginIdentifier();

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
            outcome = AuthAuditOutcome.Success;
            failureCode = null;
        }

        await _authAuditService.RecordAsync(
            HttpContext.CreateAuthAuditRecord(
                actorType,
                actorId,
                loginIdentifier,
                AuthAuditAction.Logout,
                outcome,
                AuthAuditMethod.BearerToken,
                failureCode,
                latitude,
                longitude),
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
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Manager,
                    managerId,
                    User.GetAuditLoginIdentifier(),
                    AuthAuditAction.PasswordReset,
                    AuthAuditOutcome.Success,
                    AuthAuditMethod.BearerToken),
                HttpContext.RequestAborted);
            return Ok(new { message = "Password updated successfully.", token, expires });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { error = ex.Message });
        }
    }

    [Authorize(Policy = "RequireSuperManager")]
    [HttpPost("{managerId:guid}/force-password-reset")]
    public async Task<IActionResult> ForcePasswordReset(Guid managerId, CancellationToken cancellationToken)
    {
        try
        {
            var (profile, temporaryPassword) = await _managerService.ForcePasswordResetAsync(managerId);
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Manager,
                    profile.ManagerId,
                    profile.Username,
                    AuthAuditAction.PasswordReset,
                    AuthAuditOutcome.Success,
                    AuthAuditMethod.BearerToken),
                cancellationToken);
            return Ok(new { profile, temporaryPassword });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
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
    [HttpPost("test-email")]
    public async Task<IActionResult> SendTestEmail([FromBody] SendTestEmailDto dto)
    {
        var template = string.IsNullOrWhiteSpace(dto.Template) ? "generic" : dto.Template.Trim().ToLowerInvariant();
        var baseUrl = (_config["App:BaseUrl"] ?? string.Empty).TrimEnd('/');

        try
        {
            if (template == "generic")
            {
                await _emailSender.SendEmailAsync(
                    dto.To,
                    "Campus Hostels test email",
                    "<p>This is a test email from the Campus Hostels API. If you received it, email delivery is working.</p>");
                return Ok(new { message = "Test email accepted by the email provider.", template });
            }

            var sample = await BuildSampleEmailAsync(template, baseUrl);
            if (sample is null)
            {
                return BadRequest(new { error = "Template must be 'generic', 'password-reset', or 'payment'." });
            }

            await _emailSender.SendEmailAsync(dto.To, sample.Value.Subject, sample.Value.Html);
            return Ok(new { message = "Test email accepted by the email provider.", template });
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = ex.Message });
        }
    }

    private static async Task<(string Subject, string Html)?> BuildSampleEmailAsync(string template, string baseUrl)
    {
        var year = DateTime.UtcNow.Year.ToString();
        var logoUrl = $"{baseUrl}/rentin-mark.png";

        switch (template)
        {
            case "password-reset":
            {
                var html = await EmailTemplateRenderer.RenderAsync("PasswordReset.html", new Dictionary<string, string?>
                {
                    ["FirstName"] = "Test User",
                    ["ResetUrl"] = $"{baseUrl}/password-reset?token=SAMPLE-TOKEN&Email=test%40example.com",
                    ["LogoUrl"] = logoUrl,
                    ["Year"] = year
                });
                return ("Reset your RentIn password (sample)", html);
            }
            case "payment":
            {
                const string reference = "PAY-SAMPLE-000001";
                var html = await EmailTemplateRenderer.RenderAsync("PaymentConfirmation.html", new Dictionary<string, string?>
                {
                    ["FirstName"] = "Test User",
                    ["Amount"] = "GHS 500.00",
                    ["Reference"] = reference,
                    ["PaidAt"] = DateTime.UtcNow.ToString("dd MMM yyyy, HH:mm") + " UTC",
                    ["PropertyName"] = "Campus Hostels Demo",
                    ["RoomNumber"] = "A1",
                    ["TotalPaid"] = "GHS 1,000.00",
                    ["BalanceRemaining"] = "GHS 500.00",
                    ["ReceiptUrl"] = $"{baseUrl}/payments/receipt/{reference}",
                    ["LogoUrl"] = logoUrl,
                    ["Year"] = year
                });
                return ($"Payment received - {reference} (sample)", html);
            }
            default:
                return null;
        }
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
