namespace CampusHostels.API.Application.Services;

/// <summary>
/// The single place rent is priced. A unit's <c>Cost</c> is the rent for a year; a tenancy is paid in full up front for
/// the chosen duration. The server always works the amount out itself, so a client can never choose what to pay.
/// </summary>
public static class TenancyPricing
{
    /// <summary>Durations a customer can book, in months.</summary>
    public static readonly IReadOnlyList<int> AllowedDurationMonths = [6, 12, 24];

    public static decimal TotalRent(decimal annualCost, int durationMonths) =>
        Math.Round(annualCost * durationMonths / 12m, 2, MidpointRounding.AwayFromZero);
}
