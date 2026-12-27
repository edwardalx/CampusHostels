using CampusHostels.API.API.Extensions;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Security.Claims;

namespace CampusHostels.API.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AccountsController : ControllerBase
{
    private readonly IAccountService _accountService;
    private readonly IPasswordResetService _passwordResetService;
    private readonly IAuthAuditService _authAuditService;

    public AccountsController(
        IAccountService accountService,
        IPasswordResetService passwordResetService,
        IAuthAuditService authAuditService)
    {
        _accountService = accountService;
        _passwordResetService = passwordResetService;
        _authAuditService = authAuditService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        try
        {
            var response = await _accountService.RegisterAsync(dto);
            return CreatedAtAction(null, new { id = response.Email }, response);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto, CancellationToken cancellationToken)
    {
        var loginIdentifier = string.IsNullOrWhiteSpace(dto.Email) ? dto.PhoneNumber : dto.Email;
        try
        {
            var challenge = await _accountService.LoginAsync(dto, cancellationToken);
            return Ok(challenge);
        }
        catch (UnauthorizedAccessException ex)
        {
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Customer,
                    null,
                    loginIdentifier,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Failure,
                    AuthAuditMethod.Password,
                    "invalid_credentials_or_account"),
                cancellationToken);
            return Unauthorized(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    [HttpPost("verify-login-otp")]
    public async Task<IActionResult> VerifyLoginOtp([FromBody] VerifyLoginOtpDto dto, CancellationToken cancellationToken)
    {
        if (dto.ChallengeId == Guid.Empty)
        {
            return BadRequest(new { error = "A valid verification challenge is required." });
        }

        try
        {
            var response = await _accountService.VerifyLoginOtpAsync(dto.ChallengeId, dto.Code, cancellationToken);
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Customer,
                    response.TenantId,
                    response.Email,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Success,
                    AuthAuditMethod.Password),
                cancellationToken);
            return Ok(response);
        }
        catch (LoginOtpException ex)
        {
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Customer,
                    null,
                    ex.LoginIdentifier,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Failure,
                    AuthAuditMethod.Password,
                    "invalid_or_expired_otp"),
                cancellationToken);
            return Unauthorized(new { error = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { error = ex.Message });
        }
    }

    [HttpPost("resend-login-otp")]
    public async Task<IActionResult> ResendLoginOtp([FromBody] ResendLoginOtpDto dto, CancellationToken cancellationToken)
    {
        if (dto.ChallengeId == Guid.Empty)
        {
            return BadRequest(new { error = "A valid verification challenge is required." });
        }

        try
        {
            var challenge = await _accountService.ResendLoginOtpAsync(dto.ChallengeId, cancellationToken);
            return Ok(challenge);
        }
        catch (LoginOtpCooldownException ex)
        {
            Response.Headers.RetryAfter = ex.RetryAfterSeconds.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                error = ex.Message,
                retryAfterSeconds = ex.RetryAfterSeconds
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
    [HttpPost("google-login")]
    public async Task<IActionResult> GoogleLogin([FromBody] GoogleAuthDto dto, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _accountService.GoogleLoginAsync(dto.IdToken);
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Customer,
                    result.TenantId,
                    result.Email,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Success,
                    AuthAuditMethod.Google),
                cancellationToken);
            return Ok(result);
        }
        catch (UnauthorizedAccessException ex)
        {
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Customer,
                    null,
                    null,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Failure,
                    AuthAuditMethod.Google,
                    "google_authentication_rejected"),
                cancellationToken);
            return Unauthorized(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Google sign-in has not been configured (missing client ID) on this server.
            await _authAuditService.RecordAsync(
                HttpContext.CreateAuthAuditRecord(
                    AuthAuditActorType.Customer,
                    null,
                    null,
                    AuthAuditAction.Login,
                    AuthAuditOutcome.Failure,
                    AuthAuditMethod.Google,
                    "google_provider_unavailable"),
                cancellationToken);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    /// <summary>Records a customer logout request when a bearer session was supplied.</summary>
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
        var actorType = AuthAuditActorType.Customer;
        Guid? actorId = null;
        var outcome = AuthAuditOutcome.Failure;
        var failureCode = "invalid_or_wrong_session";
        var loginIdentifier = User.GetAuditLoginIdentifier();

        if (User.Identity?.IsAuthenticated == true &&
            !User.HasClaim("scope", "manager") &&
            User.TryGetTenantId(out var tenantId))
        {
            actorType = AuthAuditActorType.Customer;
            actorId = tenantId;
            outcome = AuthAuditOutcome.Success;
            failureCode = null;
        }
        else if (User.Identity?.IsAuthenticated == true &&
                 User.HasClaim("scope", "manager") &&
                 Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId))
        {
            actorType = AuthAuditActorType.Manager;
            actorId = managerId;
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

    [HttpPost("check-email-phone")]
    public async Task<IActionResult> CheckEmailPhone([FromBody] LoginDto dto)
    {
        var result = await _accountService.EmailPhoneNoCheckAsync(dto);
        return Ok(result);
    }

    [HttpGet("check-email-phone")]
    public async Task<IActionResult> CheckEmailPhone([FromQuery] string email, [FromQuery] string phoneNumber)
    {
        var dto = new LoginDto { Email = email, PhoneNumber = phoneNumber };
        var result = await _accountService.EmailPhoneNoCheckAsync(dto);
        return Ok(result);
    }
    // POST: /api/account/request-reset
    [HttpPost("request-reset")]
    public async Task<IActionResult> RequestReset([FromBody] RequestPasswordResetDto dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        await _passwordResetService.RequestPasswordResetAsync(dto);
        // Always return 200 to avoid revealing account existence
        return Ok(new { message = "If an account with that email exists, a reset link was sent." });
    }

    // GET: /api/account/verify-reset?token=xxx&email=yyy
    [HttpPost("verify-reset")]
    public async Task<IActionResult> VerifyReset([FromBody] ResetPasswordDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Token) ||
    (string.IsNullOrWhiteSpace(dto.Email) && string.IsNullOrWhiteSpace(dto.PhoneNumber)))
        {
            return BadRequest(new { message = "Token and either email or phone number are required" });
        }

        var valid = await _passwordResetService.VerifyResetTokenAsync(dto);
        if (!valid) return BadRequest(new { message = "Invalid or expired token" });
        return Ok(new { message = "Token is valid" });
    }

    // POST: /api/account/reset-password
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var success = await _passwordResetService.ResetPasswordAsync(dto);
        if (!success) return BadRequest(new { message = "Invalid token or unable to reset password" });
        return Ok(new { message = "Password has been reset" });
    }
    // POST: /api/account/update
    [Authorize]
    [HttpPost("update")]
    public async Task<IActionResult> UpdateUser([FromBody] UpdateUserDto dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        // A signed-in user may only edit their own profile. Previously the account to change came from
        // the request body, so any tenant could change another tenant's phone number and then take the
        // account over through password reset.
        var callerEmail = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
        if (string.IsNullOrWhiteSpace(callerEmail)
            || !string.Equals(callerEmail.Trim(), dto.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        var success = await _accountService.UpdateUserAsync(dto);
        if (!success) return BadRequest(new { message = "User not found" });
        return Ok(new { message = "User updated successfully" });
    }
    [Authorize]
    [HttpGet("liked-hostels")]
    public async Task<IActionResult> GetLikedHostels([FromQuery] Guid tenantId)
    {
        if (!User.TryGetTenantId(out var callerTenantId)) return Unauthorized();
        if (callerTenantId != tenantId) return Forbid();

        var result = await _accountService.GetUserLikedHostelsAsync(tenantId);
        return Ok(result);
    }
    [Authorize]
    [HttpPost("liked-hostels/add")]
    public async Task<IActionResult> AddLikedHostel([FromQuery] Guid tenantId, [FromQuery] int hostelId)
    {
        if (!User.TryGetTenantId(out var callerTenantId)) return Unauthorized();
        if (callerTenantId != tenantId) return Forbid();

        var result = await _accountService.AddLikedHostelAsync(tenantId, hostelId);
        return Ok(result);
    }
    [Authorize]
    [HttpPost("liked-hostels/remove")]
    public async Task<IActionResult> RemoveLikedHostel([FromQuery] Guid tenantId, [FromQuery] int hostelId)
    {
        if (!User.TryGetTenantId(out var callerTenantId)) return Unauthorized();
        if (callerTenantId != tenantId) return Forbid();

        var result = await _accountService.RemoveLikedHostelAsync(tenantId, hostelId);
        return Ok(result);
    }

}
