using System;
using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Domain.Entities;

public class Payment
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = CurrencyTypes.GHS.ToString();
    public string? Phone { get; set; }
    public PaymentProvider Provider { get; set; } = PaymentProvider.Paystack;
    public string Reference { get; set; } = string.Empty;
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public string? Channel { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }

    /// <summary>
    /// Optimistic-concurrency token. Changed whenever the payment is verified so that two simultaneous
    /// verifications (webhook + browser callback) cannot both credit the tenancy.
    /// </summary>
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

    public int UnitId { get; set; }
    public Unit? Unit { get; set; }
    public Guid TenantId { get; set; }
    public int? TenancyAgreementId { get; set; }
    public TenancyAgreement? TenancyAgreement { get; set; }
}
