namespace CampusHostels.API.Domain.Entities;

/// <summary>
/// Records that a "your tenancy is ending" reminder email has been sent, so each reminder
/// (90, 30, 7 and 1 days before the end date) goes out at most once per tenancy.
/// </summary>
public class TenancyReminder
{
    public int Id { get; set; }
    public int TenancyAgreementId { get; set; }
    public TenancyAgreement? TenancyAgreement { get; set; }

    /// <summary>The reminder bucket: 90, 30, 7 or 1 day(s) before the contract end date.</summary>
    public int DaysBefore { get; set; }

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
