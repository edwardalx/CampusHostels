using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace CampusHostels.API.Application.Tests;

public class PaymentServiceTests
{
    private static PaymentService CreateService(ApplicationDbContext context, IEmailSender emailSender = null)
    {
        return new PaymentService(
            context,
            new StubPaystackService(),
            CreateConfig(),
            new StubTenancyRepository(),
            new NoOpNotifier(),
            emailSender ?? new RecordingEmailSender(),
            NullLogger<PaymentService>.Instance);
    }

    private static IConfiguration CreateConfig()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://example.test"
            })
            .Build();
    }

    private ApplicationDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task InitializePaymentAsync_ValidTenancy_CreatesPaymentRecord()
    {
        var context = CreateInMemoryContext();
        var service = CreateService(context);
        var tenancy = await SeedValidTenancyAsync(context);

        var (reference, authUrl) = await service.InitializePaymentAsync(tenancy.Id, 500m);

        Assert.NotNull(reference);
        Assert.NotEmpty(reference);
        Assert.NotNull(authUrl);
        Assert.Contains("checkout.paystack.com", authUrl);

        var payment = await context.Payments.FirstOrDefaultAsync(p => p.Reference == reference);
        Assert.NotNull(payment);
        Assert.Equal(500m, payment.Amount);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    [Fact]
    public async Task InitializePaymentAsync_InvalidTenancy_ThrowsException()
    {
        var context = CreateInMemoryContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.InitializePaymentAsync(999, 500m));
    }

    [Fact]
    public async Task VerifyPaymentAsync_ValidReference_UpdatesPaymentStatus()
    {
        var context = CreateInMemoryContext();
        var service = CreateService(context);
        var tenancy = await SeedValidTenancyAsync(context);

        var (reference, _) = await service.InitializePaymentAsync(tenancy.Id, 500m);
        var verified = await service.VerifyPaymentAsync(reference);

        Assert.NotNull(verified);
        Assert.Equal(PaymentStatus.Success.ToString(), verified.Status);
        Assert.NotEqual(default, verified.CreatedAt);

        var summary = await context.PaymentSummaries
            .FirstOrDefaultAsync(s => s.TenancyAgreementId == tenancy.Id);
        Assert.NotNull(summary);
        Assert.Equal(500m, summary.TotalAmountPaid);
        Assert.NotNull(summary.LastPaymentDate);
    }

    [Fact]
    public async Task VerifyPaymentAsync_Success_SendsConfirmationEmailOnce()
    {
        var context = CreateInMemoryContext();
        var email = new RecordingEmailSender();
        var service = CreateService(context, email);
        var tenancy = await SeedValidTenancyAsync(context);

        var (reference, _) = await service.InitializePaymentAsync(tenancy.Id, 500m);
        await service.VerifyPaymentAsync(reference);
        await service.VerifyPaymentAsync(reference);

        var sent = Assert.Single(email.Sent);
        Assert.Equal("noreply@campushostels.local", sent.To);
        Assert.Contains("Payment received", sent.Subject);
        Assert.Contains("GHS 500.00", sent.Html);
        Assert.Contains(reference, sent.Html);
        Assert.Contains("/payments/receipt/", sent.Html);
    }

    [Fact]
    public async Task VerifyPaymentAsync_EmailFailure_StillCompletesPayment()
    {
        var context = CreateInMemoryContext();
        var service = CreateService(context, new ThrowingEmailSender());
        var tenancy = await SeedValidTenancyAsync(context);

        var (reference, _) = await service.InitializePaymentAsync(tenancy.Id, 500m);
        var verified = await service.VerifyPaymentAsync(reference);

        Assert.Equal(PaymentStatus.Success.ToString(), verified.Status);
    }

    [Fact]
    public async Task GetPaymentsByTenancyAsync_MultiplePayments_ReturnsAll()
    {
        var context = CreateInMemoryContext();
        var service = CreateService(context);
        var tenancy = await SeedValidTenancyAsync(context);

        await service.InitializePaymentAsync(tenancy.Id, 250m);
        await service.InitializePaymentAsync(tenancy.Id, 250m);

        var payments = await service.GetPaymentsByTenancyAsync(tenancy.Id);

        Assert.NotNull(payments);
        Assert.Equal(2, payments.Count());
    }

    private static async Task<TenancyAgreement> SeedValidTenancyAsync(ApplicationDbContext context)
    {
        var tenantId = Guid.NewGuid();
        var user = new User
        {
            TenantId = tenantId,
            PhoneNumber = "0000000000",
            FirstName = "Test",
            LastName = "Tenant",
            Email = "noreply@campushostels.local",
            PasswordHash = "not-a-real-password-hash",
            IsActive = true
        };
        var property = new Property { Name = $"Payment Test Property {Guid.NewGuid():N}", Location = "Accra" };
        context.Users.Add(user);
        context.Properties.Add(property);
        await context.SaveChangesAsync();

        var unit = new Unit
        {
            PropertyId = property.Id,
            Floor = 1,
            RoomNumber = "A1",
            MaxNoOfPeople = 2,
            Cost = 500m
        };
        context.Units.Add(unit);
        await context.SaveChangesAsync();

        var tenancy = new TenancyAgreement
        {
            UnitId = unit.Id,
            PropertyId = property.Id,
            TenantId = tenantId,
            ContractStartDate = DateTime.UtcNow.AddDays(-10),
            ContractDurationMonths = 1
        };
        context.TenancyAgreements.Add(tenancy);
        await context.SaveChangesAsync();
        return tenancy;
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Html)> Sent { get; } = new();

        public Task SendEmailAsync(string to, string subject, string htmlMessage, string display = "Campus Hostels")
        {
            Sent.Add((to, subject, htmlMessage));
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public Task SendEmailAsync(string to, string subject, string htmlMessage, string display = "Campus Hostels")
            => throw new InvalidOperationException("SMTP unavailable");
    }
}

public sealed class StubPaystackService : IPaystackService
{
    public Task<(string AuthorizationUrl, string Reference)> InitializeTransactionAsync(decimal amount, string email, string callbackUrl, string reference, string currency = "GHS", object? metadata = null)
        => Task.FromResult(($"https://checkout.paystack.com/{reference}", reference));

    public Task<(bool IsValid, string? Channel, string? GatewayResponse)> VerifyTransactionAsync(string reference)
        => Task.FromResult((true, "card", "approved"));

    public Task<bool> ValidateWebhookSignatureAsync(string payload, string signatureHeader)
        => Task.FromResult(true);
}

public sealed class StubTenancyRepository : ITenancyRepository
{
    public Task<TenancyAgreement> AddAsync(TenancyAgreement tenancy) => Task.FromResult(tenancy);

    public Task<TenancyAgreement?> GetByIdAsync(int id) => Task.FromResult<TenancyAgreement?>(null);

    public Task<List<TenancyAgreement>> GetPaidTenancyAsync(Guid tenantId) => Task.FromResult(new List<TenancyAgreement>());

    public Task<List<TenancyAgreement>> GetActiveTenanciesByUnitAsync(int propertyId, int unitId) => Task.FromResult(new List<TenancyAgreement>());

    public Task SaveChangesAsync() => Task.CompletedTask;
}

public sealed class NoOpNotifier : IManagerActivityNotifier
{
    public void Notify(int propertyId, string title, string body, string url) { }
}
