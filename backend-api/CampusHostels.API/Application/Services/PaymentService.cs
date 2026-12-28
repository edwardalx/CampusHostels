using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace CampusHostels.API.Application.Services;

public class PaymentService : IPaymentService
{
    private readonly ApplicationDbContext _db;
    private readonly IPaystackService _paystack;
    private readonly ITenancyRepository _repo;
    private readonly string _baseUrl;
    private readonly IManagerActivityNotifier _notifier;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<PaymentService> _logger;


    public PaymentService(
        ApplicationDbContext db,
        IPaystackService paystack,
        IConfiguration config,
        ITenancyRepository repo,
        IManagerActivityNotifier notifier,
        IEmailSender emailSender,
        ILogger<PaymentService> logger)
    {
        _notifier = notifier;
        _db = db;
        _repo = repo;
        _paystack = paystack;
        _emailSender = emailSender;
        _logger = logger;

        _baseUrl = config["App:BaseUrl"]
        ?? throw new Exception("App BaseUrl not configured");
    }

    // ------------------------------
    // Main DTO-based Initialize
    // ------------------------------
    public async Task<(string Reference, string AuthorizationUrl)> InitializePaymentAsync(InitializePaymentRequest request)
    {
        // 1️⃣ Validate tenancy
        var tenancy = await _db.TenancyAgreements
            .Include(t => t.Unit)
            .FirstOrDefaultAsync(t => t.Id == request.TenancyId)
            ?? throw new InvalidOperationException($"Tenancy {request.TenancyId} not found.");

        // The customer does not choose the amount: it is the full rent for the booked duration, less anything
        // already paid. request.Amount is deliberately ignored.
        var annualCost = tenancy.Unit?.Cost
            ?? throw new InvalidOperationException("This room does not have a price set yet.");
        var amountDue = TenancyPricing.TotalRent(annualCost, tenancy.ContractDurationMonths) - (tenancy.TotalAmountPaid ?? 0m);
        if (amountDue <= 0)
            throw new InvalidOperationException("This tenancy has already been paid in full.");

        if (request.UnitId != null && request.UnitId != tenancy.UnitId)
            throw new InvalidOperationException("Unit ID is not valid for this tenancy.");

        // 2️⃣ Validate tenant
        var tenant = await _db.Users.FirstOrDefaultAsync(u => u.TenantId == tenancy.TenantId)
            ?? throw new InvalidOperationException($"Tenant {tenancy.TenantId} not found.");

        if (tenant.Email != request.Email)
            throw new ArgumentException("Customer email does not match tenant email on record.");

        if (tenant.PhoneNumber != request.Phone)
            throw new ArgumentException("Customer Phone number does not match tenant email on record.");

        // 3️⃣ Generate reference
        var reference = $"PAY-{Guid.NewGuid():N}".Substring(0, 18);
        if (string.IsNullOrWhiteSpace(request.CallbackUrl))
        {
            request.CallbackUrl = $"{_baseUrl}/payments/receipt/{reference}";
        }

        // 4️⃣ Create Payment entity
        var payment = new Payment
        {
            TenancyAgreementId = request.TenancyId,
            UnitId = tenancy.UnitId,
            Amount = amountDue,
            TenantId = tenancy.TenantId,
            Channel = request.Provider?.ToString() ?? "unknown",
            Phone = request.Phone ?? throw new InvalidOperationException("Tenant phone number is required."),
            Reference = reference,
            Status = PaymentStatus.Pending,
            Email = request.Email,
            Currency = request.Currency,
            CreatedAt = DateTime.UtcNow
        };

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        // 5️⃣ Initialize Paystack transaction
        var metadata = new
        {
            phone = request.Phone,
            provider = request.Provider,
            unit_id = request.UnitId ?? payment.UnitId,
            tenancy_id = request.TenancyId
        };

        var (authUrl, paystackRef) = await _paystack.InitializeTransactionAsync(
            amountDue,
            request.Email,
            request.CallbackUrl,
            payment.Reference,
            request.Currency,
            metadata
        );

        payment.Reference = !string.IsNullOrEmpty(paystackRef) ? paystackRef : payment.Reference;
        await _db.SaveChangesAsync();

        return (payment.Reference, authUrl);
    }

    // ------------------------------
    // Interface Overloads (backwards-compatible)
    // ------------------------------
    public Task<(string Reference, string AuthorizationUrl)> InitializePaymentAsync(int tenancyId, decimal amount)
    {
        var request = new InitializePaymentRequest
        {
            TenancyId = tenancyId,
            Amount = amount,
            Email = "noreply@campushostels.local",
            CallbackUrl = string.Empty,
            Phone = "0000000000",
            Currency = "GHS",
            Provider = PaymentProvider.Paystack
        };

        return InitializePaymentAsync(request);
    }

    public Task<(string Reference, string AuthorizationUrl)> InitializePaymentAsync(int tenancyId, decimal amount, string customerEmail, string callbackUrl)
    {
        var request = new InitializePaymentRequest
        {
            TenancyId = tenancyId,
            Amount = amount,
            Email = customerEmail,
            CallbackUrl = callbackUrl,
            Phone = "0000000000",
            Currency = "GHS",
            Provider = PaymentProvider.Paystack
        };

        return InitializePaymentAsync(request);
    }

    public async Task<(string Reference, string AuthorizationUrl)> InitializePaymentAsync(int tenancyId, decimal amount, string customerEmail, string? callbackUrl, string? phone = null, string? provider = null, int? unitId = null, string currency = "GHS")
    {
        var request = new InitializePaymentRequest
        {
            TenancyId = tenancyId,
            Amount = amount,
            Email = customerEmail,
            CallbackUrl = callbackUrl,
            Phone = phone ?? "0000000000",
            Provider = !string.IsNullOrEmpty(provider) ? Enum.Parse<PaymentProvider>(provider) : PaymentProvider.Paystack,
            UnitId = unitId,
            Currency = currency
        };

        return await InitializePaymentAsync(request);
    }

    // ------------------------------
    // Payment Verification
    // ------------------------------
    public async Task<PaymentDto> VerifyPaymentAsync(string reference)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(p => p.Reference == reference)
            ?? throw new InvalidOperationException($"Payment {reference} not found.");

        if (payment.Status == PaymentStatus.Success)
        {
            _logger.LogDebug("Payment {PaymentId} was already verified; skipping duplicate processing.", payment.Id);
            return MapToDto(payment);
        }

        var (isValid, actualChannel, _, paidAmount, paidCurrency) = await _paystack.VerifyTransactionAsync(reference);

        if (!string.IsNullOrEmpty(actualChannel))
            payment.Channel = actualChannel;

        // The amount is chosen by the client when the payment is initialised, so never trust it on its own:
        // Paystack must confirm that exactly this amount, in this currency, was actually charged.
        if (isValid && !ChargeMatches(payment, paidAmount, paidCurrency))
        {
            _logger.LogWarning(
                "Payment {PaymentId} rejected: Paystack charged {PaidAmount} {PaidCurrency} but {Expected} {ExpectedCurrency} was expected.",
                payment.Id, paidAmount, paidCurrency, payment.Amount, payment.Currency);
            isValid = false;
        }

        if (!isValid)
        {
            payment.Status = PaymentStatus.Failed;
            payment.PaidAt = DateTime.UtcNow;
            payment.ConcurrencyStamp = Guid.NewGuid();
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another verification got there first; report whatever it recorded.
                return await ReloadAsDtoAsync(payment);
            }
            _logger.LogWarning(
                "Payment {PaymentId} verification failed for tenant {TenantId}.",
                payment.Id,
                payment.TenantId);
            return MapToDto(payment);
        }

        payment.Status = PaymentStatus.Success;
        payment.PaidAt = DateTime.UtcNow;
        payment.ConcurrencyStamp = Guid.NewGuid();

        var tenancy = await _db.TenancyAgreements
            .Include(t => t.Unit)
            .Include(t => t.Property)
            .FirstAsync(t => t.Id == payment.TenancyAgreementId);
        var tenancies = await _repo.GetActiveTenanciesByUnitAsync(tenancy.Unit!.PropertyId,tenancy.UnitId);
        tenancy.TotalAmountPaid = (tenancy.TotalAmountPaid ?? 0m) + payment.Amount;
        tenancy.IsActive = true;
        var activeTenants = tenancies.Count(t => t.ContractEndDate >= DateTime.UtcNow && t.TotalAmountPaid != null);
        tenancy.Unit!.Availability = activeTenants < tenancy.Unit?.MaxNoOfPeople;
        if (tenancy.Unit != null)
        {
            tenancy.Unit.BedsLeft = tenancy.Unit.MaxNoOfPeople - activeTenants;
        }
        var totalRent = tenancy.Unit?.Cost ?? 0m;

        var summary = await _db.PaymentSummaries.FirstOrDefaultAsync(s => s.TenancyAgreementId == tenancy.Id);
        if (summary == null)
        {
            summary = new PaymentSummary
            {
                TenancyAgreementId = tenancy.Id,
                TotalAmountPaid = payment.Amount,
                LastPaymentDate = DateTime.UtcNow
            };
            _db.PaymentSummaries.Add(summary);
        }
        else
        {
            summary.TotalAmountPaid += payment.Amount;
            summary.LastPaymentDate = DateTime.UtcNow;
        }

        summary.AmountLeft = Math.Max(totalRent - summary.TotalAmountPaid, 0m);

        try
        {
            // One transaction: the payment status and the tenancy credit are saved together, and the
            // concurrency stamp makes the loser of a race fail here instead of crediting twice.
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _logger.LogInformation("Payment {PaymentId} was verified concurrently; skipping duplicate credit.", payment.Id);
            return await ReloadAsDtoAsync(payment);
        }

        _logger.LogInformation(
            "Payment {PaymentId} verified for tenant {TenantId}: {Amount} {Currency}.",
            payment.Id,
            payment.TenantId,
            payment.Amount,
            payment.Currency);

        _notifier.Notify(tenancy.Unit!.PropertyId, "Payment received", $"{payment.Currency} {payment.Amount:N2} paid for room {tenancy.Unit.RoomNumber ?? "-"}.", "/manager/payments");

        var tenant = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.TenantId == payment.TenantId);
        await SendPaymentConfirmationAsync(payment, tenancy, summary, tenant);

        return MapToDto(payment);
    }

    private static bool ChargeMatches(Payment payment, decimal? paidAmount, string? paidCurrency)
        => paidAmount is not null
           && paidAmount.Value == Math.Round(payment.Amount, 2, MidpointRounding.AwayFromZero)
           && string.Equals(paidCurrency, payment.Currency, StringComparison.OrdinalIgnoreCase);

    private async Task<PaymentDto> ReloadAsDtoAsync(Payment payment)
    {
        foreach (var entry in _db.ChangeTracker.Entries().ToList())
        {
            entry.State = EntityState.Detached;
        }

        var current = await _db.Payments.AsNoTracking().FirstAsync(p => p.Id == payment.Id);
        return MapToDto(current);
    }

    private async Task SendPaymentConfirmationAsync(
        Payment payment,
        TenancyAgreement tenancy,
        PaymentSummary summary,
        User? tenant)
    {
        var recipient = !string.IsNullOrWhiteSpace(tenant?.Email) ? tenant.Email : payment.Email;
        if (string.IsNullOrWhiteSpace(recipient))
        {
            return;
        }

        try
        {
            var receiptUrl = $"{_baseUrl}/payments/receipt/{WebUtility.UrlEncode(payment.Reference)}";
            var html = await EmailTemplateRenderer.RenderAsync("PaymentConfirmation.html", new Dictionary<string, string?>
            {
                ["FirstName"] = string.IsNullOrWhiteSpace(tenant?.FirstName) ? "there" : tenant.FirstName,
                ["Amount"] = FormatMoney(payment.Amount, payment.Currency),
                ["Reference"] = payment.Reference,
                ["PaidAt"] = (payment.PaidAt ?? DateTime.UtcNow).ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + " UTC",
                ["PropertyName"] = tenancy.Property?.Name ?? "-",
                ["RoomNumber"] = tenancy.Unit?.RoomNumber ?? "-",
                ["TotalPaid"] = FormatMoney(summary.TotalAmountPaid, payment.Currency),
                ["BalanceRemaining"] = FormatMoney(summary.AmountLeft, payment.Currency),
                ["ReceiptUrl"] = receiptUrl,
                ["LogoUrl"] = $"{_baseUrl}/rentin-mark.png",
                ["Year"] = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture)
            });

            await _emailSender.SendEmailAsync(recipient, $"Payment received - {payment.Reference}", html);
            _logger.LogInformation("Payment confirmation email sent for payment {PaymentId}.", payment.Id);
        }
        catch (Exception ex)
        {
            // The payment is already recorded; an email failure must not fail verification.
            _logger.LogWarning(ex, "Failed to send payment confirmation email for payment {PaymentId}.", payment.Id);
        }
    }

    private static string FormatMoney(decimal amount, string? currency)
    {
        var code = string.IsNullOrWhiteSpace(currency) ? "GHS" : currency.Trim();
        return $"{code} {amount.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    public async Task<IEnumerable<Payment>> GetPaymentsByTenancyAsync(int tenancyId)
    {
        return await _db.Payments
            .Where(p => p.TenancyAgreementId == tenancyId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();
    }

    public async Task<Payment?> GetPaymentByIdAsync(int id)
    {
        return await _db.Payments.FindAsync(id);
    }
    public async Task<IEnumerable<PaymentDto>> GetPaymentsByTenantAsync(Guid tenantId)
    {
        return await _db.Payments
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new PaymentDto
            {
                Id = p.Id,
                Amount = p.Amount,
                Reference = p.Reference,
                PaidAt = p.PaidAt,
                CreatedAt = p.CreatedAt,
                Status = p.Status.ToString(),
                Channel = p.Channel,
                Currency = p.Currency
            })
            .ToListAsync();
    }

    public Task<bool> TenantOwnsTenancyAsync(int tenancyId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return _db.TenancyAgreements
            .AsNoTracking()
            .AnyAsync(tenancy => tenancy.Id == tenancyId && tenancy.TenantId == tenantId, cancellationToken);
    }

    public Task<Guid?> GetPaymentTenantIdAsync(string reference, CancellationToken cancellationToken = default)
    {
        return _db.Payments
            .AsNoTracking()
            .Where(payment => payment.Reference == reference)
            .Select(payment => (Guid?)payment.TenantId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private PaymentDto MapToDto(Payment payment)
    {
        return new PaymentDto
        {
            Id = payment.Id,
            Amount = payment.Amount,
            Reference = payment.Reference,
            PaidAt = payment.PaidAt,
            CreatedAt = payment.CreatedAt,
            Status = payment.Status.ToString(),
            Channel = payment.Channel,
            Currency = payment.Currency
        };
    }
}
