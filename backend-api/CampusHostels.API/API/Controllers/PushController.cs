using CampusHostels.API.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusHostels.API.API.Controllers;

/// <summary>Lets a signed-in manager register or remove a device for Web Push alerts.</summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "RequireManager")]
public class PushController : ControllerBase
{
    private const int MaxSubscriptionsPerManager = 10;
    private const int MaxFieldLength = 2048;

    private readonly IManagerPushSubscriptionService _subscriptions;
    private readonly IPushNotificationService _push;

    public PushController(IManagerPushSubscriptionService subscriptions, IPushNotificationService push)
    {
        _subscriptions = subscriptions;
        _push = push;
    }

    public sealed class SubscribeDto
    {
        public string Endpoint { get; set; } = string.Empty;
        public string P256dh { get; set; } = string.Empty;
        public string Auth { get; set; } = string.Empty;
    }

    public sealed class UnsubscribeDto
    {
        public string Endpoint { get; set; } = string.Empty;
    }

    /// <summary>The VAPID public key the browser needs to subscribe. 503 when push is not configured.</summary>
    [HttpGet("public-key")]
    public IActionResult GetPublicKey() =>
        _push.IsEnabled
            ? Ok(new { publicKey = _push.PublicKey })
            : StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Push notifications are not configured." });

    [HttpPost("subscribe")]
    public async Task<IActionResult> Subscribe([FromBody] SubscribeDto dto, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId)) return Unauthorized();

        if (!Uri.TryCreate(dto.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(dto.P256dh) || string.IsNullOrWhiteSpace(dto.Auth)
            || dto.Endpoint.Length > MaxFieldLength || dto.P256dh.Length > 256 || dto.Auth.Length > 64)
        {
            return BadRequest(new { error = "Invalid push subscription." });
        }

        var saved = await _subscriptions.SubscribeAsync(managerId, dto.Endpoint, dto.P256dh, dto.Auth, cancellationToken);
        if (!saved)
        {
            return BadRequest(new { error = $"You can register at most {MaxSubscriptionsPerManager} devices." });
        }

        return NoContent();
    }

    /// <summary>Sends a test alert to the signed-in manager's own devices, to confirm push works.</summary>
    [HttpPost("test")]
    public async Task<IActionResult> SendTest()
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId)) return Unauthorized();
        if (!_push.IsEnabled) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Push notifications are not configured." });

        var delivered = await _push.SendTestAsync(managerId);
        return Ok(new { delivered });
    }

    [HttpPost("unsubscribe")]
    public async Task<IActionResult> Unsubscribe([FromBody] UnsubscribeDto dto, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("managerId")?.Value, out var managerId)) return Unauthorized();

        await _subscriptions.UnsubscribeAsync(managerId, dto.Endpoint, cancellationToken);
        return NoContent();
    }
}
