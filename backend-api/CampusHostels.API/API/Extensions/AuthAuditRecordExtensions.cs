using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Enums;
using System.Security.Claims;

namespace CampusHostels.API.API.Extensions;

public static class AuthAuditRecordExtensions
{
    public static AuthAuditRecord CreateAuthAuditRecord(
        this HttpContext context,
        AuthAuditActorType actorType,
        Guid? actorId,
        string? loginIdentifier,
        AuthAuditAction action,
        AuthAuditOutcome outcome,
        AuthAuditMethod method,
        string? failureCode = null,
        double? latitude = null,
        double? longitude = null)
    {
        return new AuthAuditRecord(
            actorType,
            actorId,
            loginIdentifier,
            action,
            outcome,
            method,
            failureCode,
            context.Connection.RemoteIpAddress?.ToString(),
            context.Request.Headers.UserAgent.ToString(),
            latitude,
            longitude);
    }

    public static (double? Latitude, double? Longitude) NormalizeCoordinates(double? latitude, double? longitude)
    {
        var validLatitude = latitude is >= -90 and <= 90 ? latitude : null;
        var validLongitude = longitude is >= -180 and <= 180 ? longitude : null;
        return (validLatitude, validLongitude);
    }

    // Manager tokens carry a username claim; older manager tokens and customer tokens fall back to email.
    public static string? GetAuditLoginIdentifier(this ClaimsPrincipal user)
        => user.FindFirst("username")?.Value ?? user.FindFirst(ClaimTypes.Email)?.Value;
}
