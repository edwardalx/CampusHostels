namespace CampusHostels.API.Application.DTOs;

/// <summary>A recorded authentication or logout event.</summary>
public sealed record AuthAuditEventDto(
    long Id,
    string ActorType,
    Guid? ActorId,
    string? LoginIdentifier,
    string Action,
    string Outcome,
    string Method,
    string? FailureCode,
    string? IpAddress,
    string? UserAgent,
    double? Latitude,
    double? Longitude,
    DateTimeOffset OccurredAt);

/// <summary>A page of authentication events and the total matching event count.</summary>
public sealed record AuthAuditPageDto(
    IReadOnlyList<AuthAuditEventDto> Events,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
