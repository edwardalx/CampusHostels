using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Application.Interfaces;

public interface IAuthAuditService
{
    Task RecordAsync(AuthAuditRecord record, CancellationToken cancellationToken);

    Task<AuthAuditPageDto> GetEventsAsync(
        AuthAuditActorType actorType,
        AuthAuditAction? action,
        AuthAuditOutcome? outcome,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<int> DeleteBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}

public sealed record AuthAuditRecord(
    AuthAuditActorType ActorType,
    Guid? ActorId,
    string? LoginIdentifier,
    AuthAuditAction Action,
    AuthAuditOutcome Outcome,
    AuthAuditMethod Method,
    string? FailureCode,
    string? IpAddress,
    string? UserAgent,
    double? Latitude = null,
    double? Longitude = null);
