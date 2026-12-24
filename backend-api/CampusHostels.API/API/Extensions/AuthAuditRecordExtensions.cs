using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Enums;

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
}
