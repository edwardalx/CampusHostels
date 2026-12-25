using System;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CampusHostels.Api.IntegrationTests;

public sealed class EmailApiTests(CampusHostelsApiFactory factory) : IClassFixture<CampusHostelsApiFactory>
{
    [Fact]
    public async Task TestEmail_RequiresSuperManager_AndValidAddress()
    {
        await factory.EnsureDatabaseCreatedAsync();

        var standardManager = CreateManager("email-standard", ManagerTier.Standard);
        var superManager = CreateManager("email-super", ManagerTier.Super);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Managers.AddRange(standardManager, superManager);
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        await using var tokenScope = factory.Services.CreateAsyncScope();
        var tokenService = tokenScope.ServiceProvider.GetRequiredService<IManagerTokenService>();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", tokenService.CreateToken(standardManager, out _));
        var denied = await client.PostAsJsonAsync(
            "/api/managers/test-email", new { to = "recipient@example.test" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", tokenService.CreateToken(superManager, out _));
        var invalid = await client.PostAsJsonAsync(
            "/api/managers/test-email", new { to = "not-an-email" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var accepted = await client.PostAsJsonAsync(
            "/api/managers/test-email", new { to = "recipient@example.test" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        var paymentSample = await client.PostAsJsonAsync(
            "/api/managers/test-email", new { to = "recipient@example.test", template = "payment" });
        Assert.Equal(HttpStatusCode.OK, paymentSample.StatusCode);

        var unknownTemplate = await client.PostAsJsonAsync(
            "/api/managers/test-email", new { to = "recipient@example.test", template = "unknown" });
        Assert.Equal(HttpStatusCode.BadRequest, unknownTemplate.StatusCode);
    }

    private static Manager CreateManager(string username, ManagerTier tier) => new()
    {
        FirstName = "Email",
        LastName = "Manager",
        Username = username,
        Email = $"{username}@example.test",
        PhoneNumber = tier == ManagerTier.Super ? "+15550202" : "+15550201",
        PasswordHash = AccountService.HashPassword("IntegrationPassword123!"),
        Tier = tier,
        IsActive = true,
        MustChangePassword = false
    };
}
