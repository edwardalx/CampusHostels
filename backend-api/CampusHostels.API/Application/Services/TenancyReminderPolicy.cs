namespace CampusHostels.API.Application.Services;

/// <summary>Decides which (if any) end-of-tenancy reminder is due for a tenancy on a given day.</summary>
public static class TenancyReminderPolicy
{
    /// <summary>Days before the contract end date at which a reminder is emailed: 3 months, 1 month, 1 week, 1 day.</summary>
    public static readonly IReadOnlyList<int> Buckets = [90, 30, 7, 1];

    /// <summary>
    /// A reminder is pointless if the whole booking window is barely longer than the reminder period
    /// (e.g. a 1-month booking should not get a "30 days left" email the day after paying).
    /// </summary>
    private const int MinimumWindowMarginDays = 7;

    /// <summary>
    /// The single reminder to send today, or null. It is the tightest bucket that has been reached and has not been
    /// sent yet, so a job that was down for a few days sends one catch-up email rather than a burst.
    /// </summary>
    public static int? DueBucket(
        DateTime today,
        DateTime windowStart,
        DateTime contractEnd,
        IReadOnlyCollection<int> alreadySent)
    {
        var daysLeft = (contractEnd.Date - today.Date).Days;
        if (daysLeft < 0) return null;

        var windowDays = (contractEnd.Date - windowStart.Date).Days;

        int? bucket = null;
        foreach (var candidate in Buckets)
        {
            if (candidate >= daysLeft && (bucket is null || candidate < bucket)) bucket = candidate;
        }

        if (bucket is null) return null;
        if (windowDays < bucket.Value + MinimumWindowMarginDays) return null;
        if (alreadySent.Contains(bucket.Value)) return null;

        return bucket;
    }

    public static string TimeLeftText(int daysLeft) => daysLeft switch
    {
        <= 0 => "today",
        1 => "tomorrow",
        _ => $"in {daysLeft} days"
    };
}
