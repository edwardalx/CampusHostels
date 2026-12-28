namespace CampusHostels.API.Application.DTOs;

public static class BookingStatus
{
    public const string Pending = "Pending";
    public const string Confirmed = "Confirmed";
    public const string CheckedIn = "Checked in";
    public const string Ended = "Ended";
}

public class RecentBookingDto
{
    public int TenancyId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string PropertyName { get; set; } = string.Empty;
    public string? RoomNumber { get; set; }
    public DateTime ContractStartDate { get; set; }
    public DateTime? ContractEndDate { get; set; }

    /// <summary>Pending (unpaid or inactive), Confirmed (starts in future), Checked in or Ended.</summary>
    public string Status { get; set; } = BookingStatus.Pending;
}

public class RecentBookingsResponseDto : PagedResponseDto
{
    public List<RecentBookingDto> Items { get; set; } = [];
}

public class AlertCountsDto
{
    public int NewActivity { get; set; }
    public int OpenMaintenance { get; set; }

    /// <summary>Active tenancies ending within the next 7 days.</summary>
    public int ExpiringSoon { get; set; }
}

public static class ExpirySeverity
{
    public const string Critical = "Critical"; // 7 days or fewer
    public const string Warning = "Warning";   // 8-30 days
    public const string Notice = "Notice";     // 31-90 days

    public static string For(int daysLeft) => daysLeft switch
    {
        <= 7 => Critical,
        <= 30 => Warning,
        _ => Notice
    };
}

public class ExpiringTenancyDto
{
    public int TenancyId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string? TenantPhone { get; set; }
    public string PropertyName { get; set; } = string.Empty;
    public string? RoomNumber { get; set; }
    public DateTime ContractEndDate { get; set; }
    /// <summary>Whole days until the end date; 0 means it ends today.</summary>
    public int DaysLeft { get; set; }
    public string Severity { get; set; } = ExpirySeverity.Notice;
    /// <summary>Which reminder emails (90/30/7/1 days before) have already gone to the tenant.</summary>
    public List<int> RemindersSent { get; set; } = [];
}

public class ExpiringSummaryDto
{
    public int Critical { get; set; }
    public int Warning { get; set; }
    public int Notice { get; set; }
}

public class ExpiringTenanciesResponseDto : PagedResponseDto
{
    public List<ExpiringTenancyDto> Items { get; set; } = [];
    /// <summary>Counts for every matching tenancy, not just the current page.</summary>
    public ExpiringSummaryDto Summary { get; set; } = new();
}

public class ActivityPageDto : PagedResponseDto
{
    public List<ActivityItemDto> Items { get; set; } = [];
}

public class ActivityItemDto
{
    /// <summary>"Booking", "Payment" or "Maintenance".</summary>
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
}
