using System.ComponentModel.DataAnnotations;
using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Application.DTOs;

public class InitializePaymentRequest
{
    [Required]
    public int TenancyId { get; set; }

    /// <summary>
    /// Ignored. The amount to pay is always calculated by the server from the unit's price and the tenancy's
    /// duration (<see cref="CampusHostels.API.Application.Services.TenancyPricing"/>); it is never taken from the client.
    /// </summary>
    public decimal Amount { get; set; }

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    public string? CallbackUrl { get; set; }

    [Required]
    [Phone]
    public string Phone { get; set; } = string.Empty;

    public PaymentProvider? Provider { get; set; } = PaymentProvider.Paystack;

    public int? UnitId { get; set; }

    [Required]
    public string Currency { get; set; } = CurrencyTypes.GHS.ToString();
}

public class VerifyRequest
{
    public string Reference { get; set; } = string.Empty;
}

public class PaymentResponseDto
{
    public string Reference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public DateTime? PaidAt { get; set; }
}