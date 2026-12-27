using System;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CampusHostels.Api.IntegrationTests;

public sealed class AuthAuditApiTests(CampusHostelsApiFactory factory) : IClassFixture<CampusHostelsApiFactory>
{
    [Fact]
    public async Task AuthEvents_AreRecordedAndAuditReadsRequirePermission()
    {
        await factory.EnsureDatabaseCreatedAsync();

        User customer;
        Manager managerWithoutPermission;
        Manager managerWithPermission;
        string password = "IntegrationPassword123!";

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            customer = new User
            {
                TenantId = Guid.NewGuid(),
                FirstName = "Audit",
                LastName = "Customer",
                Email = "audit-customer@example.test",
                PhoneNumber = "+15550101",
                PasswordHash = AccountService.HashPassword(password),
                Role = "Tenant",
                IsActive = true
            };
            managerWithoutPermission = CreateManager("audit-view-denied");
            managerWithPermission = CreateManager("audit-view-allowed");
            managerWithPermission.Functions.Add(new ManagerFunction
            {
                Manager = managerWithPermission,
                Function = FunctionType.ViewAuthAudit
            });

            db.Users.Add(customer);
            db.Managers.AddRange(managerWithoutPermission, managerWithPermission);
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        var customerLogin = new
        {
            email = "",
            phoneNumber = "+1 555 0101",
            password
        };
        client.DefaultRequestHeaders.Add(
            "X-Forwarded-For",
            "192.0.2.99, 203.0.113.42, 198.51.100.24");
        var failedCustomerLogin = await client.PostAsJsonAsync("/api/accounts/login", new
        {
            customerLogin.email,
            customerLogin.phoneNumber,
            password = "incorrect-password"
        });
        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        Assert.True(
            failedCustomerLogin.StatusCode == HttpStatusCode.Unauthorized,
            await failedCustomerLogin.Content.ReadAsStringAsync());

        var successfulCustomerLogin = await client.PostAsJsonAsync("/api/accounts/login", customerLogin);
        Assert.Equal(HttpStatusCode.OK, successfulCustomerLogin.StatusCode);
        var customerChallenge = await successfulCustomerLogin.Content.ReadFromJsonAsync<LoginOtpChallengeDto>();
        Assert.NotNull(customerChallenge);
        Assert.True(customerChallenge.RequiresOtp);

        var otpEmail = factory.EmailSender.Sent.Last(item => item.To == customer.Email);
        var otpCode = ExtractOtpCode(otpEmail.Html);
        var verifyCustomerLogin = await client.PostAsJsonAsync("/api/accounts/verify-login-otp", new
        {
            challengeId = customerChallenge.ChallengeId,
            code = otpCode
        });
        Assert.Equal(HttpStatusCode.OK, verifyCustomerLogin.StatusCode);
        var customerAuth = await verifyCustomerLogin.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.NotNull(customerAuth);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", customerAuth.Token);
        var customerLogout = await client.PostAsync("/api/accounts/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, customerLogout.StatusCode);

        // A valid customer session hitting the manager logout endpoint must still be a successful logout.
        var customerOnManagerLogout = await client.PostAsync("/api/managers/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, customerOnManagerLogout.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-customer-session");
        var failedCustomerLogout = await client.PostAsync("/api/accounts/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, failedCustomerLogout.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var failedManagerLogin = await client.PostAsJsonAsync("/api/managers/login", new
        {
            username = managerWithPermission.Username.ToUpperInvariant(),
            password = "incorrect-password"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, failedManagerLogin.StatusCode);

        var successfulManagerLogin = await client.PostAsJsonAsync("/api/managers/login", new
        {
            username = managerWithPermission.Username.ToUpperInvariant(),
            password,
            latitude = 5.6037,
            longitude = -0.1870
        });
        Assert.Equal(HttpStatusCode.OK, successfulManagerLogin.StatusCode);
        var managerAuth = await successfulManagerLogin.Content.ReadFromJsonAsync<ManagerAuthResponseDto>();
        Assert.NotNull(managerAuth);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", managerAuth.Token);
        var managerLogout = await client.PostAsJsonAsync("/api/managers/logout", new
        {
            latitude = 5.6050,
            longitude = -0.1900
        });
        Assert.Equal(HttpStatusCode.NoContent, managerLogout.StatusCode);

        // A valid manager session hitting the customer logout endpoint must still be a successful logout.
        var managerOnAccountLogout = await client.PostAsync("/api/accounts/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, managerOnAccountLogout.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-manager-session");
        var failedManagerLogout = await client.PostAsync("/api/managers/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, failedManagerLogout.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var anonymousAuditRead = await client.GetAsync("/api/auth-audit/customers");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousAuditRead.StatusCode);

        await using var tokenScope = factory.Services.CreateAsyncScope();
        var tokenService = tokenScope.ServiceProvider.GetRequiredService<IManagerTokenService>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokenService.CreateToken(managerWithoutPermission, out _));
        var deniedAuditRead = await client.GetAsync("/api/auth-audit/customers");
        Assert.Equal(HttpStatusCode.Forbidden, deniedAuditRead.StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", managerAuth.Token);
        var customerAuditResponse = await client.GetAsync("/api/auth-audit/customers?action=Login&outcome=Failure");
        Assert.Equal(HttpStatusCode.OK, customerAuditResponse.StatusCode);
        var customerAuditPage = await customerAuditResponse.Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(customerAuditPage);
        Assert.Single(customerAuditPage.Events);
        Assert.Equal("Failure", customerAuditPage.Events[0].Outcome);
        Assert.Equal("Password", customerAuditPage.Events[0].Method);
        Assert.Equal("203.0.113.42", customerAuditPage.Events[0].IpAddress);

        var customerLogoutFailures = await client.GetAsync("/api/auth-audit/customers?action=Logout&outcome=Failure");
        Assert.Equal(HttpStatusCode.OK, customerLogoutFailures.StatusCode);
        var customerLogoutFailurePage = await customerLogoutFailures.Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(customerLogoutFailurePage);
        Assert.Single(customerLogoutFailurePage.Events);

        var customerLogoutSuccesses = await client.GetAsync("/api/auth-audit/customers?action=Logout&outcome=Success");
        Assert.Equal(HttpStatusCode.OK, customerLogoutSuccesses.StatusCode);
        var customerLogoutSuccessPage = await customerLogoutSuccesses.Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(customerLogoutSuccessPage);
        Assert.Contains(customerLogoutSuccessPage.Events, item =>
            item.Outcome == "Success" &&
            item.LoginIdentifier == customer.Email);

        var managerAuditResponse = await client.GetAsync("/api/auth-audit/managers");
        Assert.Equal(HttpStatusCode.OK, managerAuditResponse.StatusCode);
        var managerAuditPage = await managerAuditResponse.Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(managerAuditPage);
        Assert.Contains(managerAuditPage.Events, item =>
            item.Action == "Logout" &&
            item.Outcome == "Success" &&
            item.LoginIdentifier == managerWithPermission.Username &&
            item.Latitude == 5.6050 &&
            item.Longitude == -0.1900);
        Assert.Contains(managerAuditPage.Events, item =>
            item.Action == "Login" &&
            item.Outcome == "Success" &&
            item.LoginIdentifier == managerWithPermission.Username &&
            item.Latitude == 5.6037 &&
            item.Longitude == -0.1870);

        var managerLoginFailures = await client.GetAsync("/api/auth-audit/managers?action=Login&outcome=Failure");
        Assert.Equal(HttpStatusCode.OK, managerLoginFailures.StatusCode);
        var managerLoginFailurePage = await managerLoginFailures.Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(managerLoginFailurePage);
        var failedManagerLoginEvent = Assert.Single(managerLoginFailurePage.Events);
        Assert.Equal(managerWithPermission.Username, failedManagerLoginEvent.LoginIdentifier);

        var managerLogoutFailures = await client.GetAsync("/api/auth-audit/managers?action=Logout&outcome=Failure");
        Assert.Equal(HttpStatusCode.OK, managerLogoutFailures.StatusCode);
        var managerLogoutFailurePage = await managerLogoutFailures.Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(managerLogoutFailurePage);
        Assert.Single(managerLogoutFailurePage.Events);

        var managerLogoutSuccessPage = await (await client.GetAsync("/api/auth-audit/managers?action=Logout&outcome=Success"))
            .Content.ReadFromJsonAsync<AuthAuditPageDto>();
        Assert.NotNull(managerLogoutSuccessPage);
        Assert.Equal(2, managerLogoutSuccessPage.TotalCount);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expiredEvent = new AuthAuditEvent
            {
                ActorType = AuthAuditActorType.Customer,
                Action = AuthAuditAction.Login,
                Outcome = AuthAuditOutcome.Failure,
                Method = AuthAuditMethod.Password,
                OccurredAt = DateTime.UtcNow.AddDays(-91)
            };
            db.AuthAuditEvents.Add(expiredEvent);
            await db.SaveChangesAsync();

            var auditService = scope.ServiceProvider.GetRequiredService<IAuthAuditService>();
            var deletedCount = await auditService.DeleteBeforeAsync(DateTimeOffset.UtcNow.AddDays(-90), CancellationToken.None);
            Assert.Equal(1, deletedCount);
            Assert.False(await db.AuthAuditEvents.AnyAsync(item => item.Id == expiredEvent.Id));
        }
    }

    private static string ExtractOtpCode(string html)
    {
        var decoded = WebUtility.HtmlDecode(html);
        var match = Regex.Match(decoded, @"\b(\d{4})\b");
        Assert.True(match.Success, "no 4-digit OTP code in email");
        return match.Groups[1].Value;
    }

    private static Manager CreateManager(string username)
    {
        return new Manager
        {
            FirstName = "Audit",
            LastName = "Manager",
            Username = username,
            Email = $"{username}@example.test",
            PhoneNumber = username == "audit-view-allowed" ? "+15550102" : "+15550103",
            PasswordHash = AccountService.HashPassword("IntegrationPassword123!"),
            Tier = ManagerTier.Standard,
            IsActive = true,
            MustChangePassword = false
        };
    }
}
