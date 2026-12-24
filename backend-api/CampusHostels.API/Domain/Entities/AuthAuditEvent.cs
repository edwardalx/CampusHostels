using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Domain.Entities;

public class AuthAuditEvent
{
    public long Id { get; set; }
    public AuthAuditActorType ActorType { get; set; }
    public Guid? ActorId { get; set; }
    public string? LoginIdentifier { get; set; }
    public AuthAuditAction Action { get; set; }
    public AuthAuditOutcome Outcome { get; set; }
    public AuthAuditMethod Method { get; set; }
    public string? FailureCode { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime OccurredAt { get; set; }
}
