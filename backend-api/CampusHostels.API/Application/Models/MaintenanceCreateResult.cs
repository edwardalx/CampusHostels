using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Application.Models;

public enum MaintenanceCreateOutcome
{
    Created,
    TenancyUnavailable,
    OpenRequestLimitReached
}

public sealed record MaintenanceCreateResult(
    MaintenanceCreateOutcome Outcome,
    int? RequestId = null,
    MaintenanceStatus? Status = null,
    int Limit = 0);

public sealed record MaintenanceStatusUpdateResult(
    int Id,
    string Status,
    DateTime UpdatedAt);
