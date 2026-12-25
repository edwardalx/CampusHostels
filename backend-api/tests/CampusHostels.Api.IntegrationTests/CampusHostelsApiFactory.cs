using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace CampusHostels.Api.IntegrationTests;

public sealed class CampusHostelsApiFactory : IAsyncLifetime
{
    private readonly SqliteConnection _databaseConnection;
    private readonly WebApplicationFactory<Program> _factory;

    public CampusHostelsApiFactory()
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = $"campushostels-integration-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared
        }.ToString();
        _databaseConnection = new SqliteConnection(connectionString);
        _databaseConnection.Open();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("JwtSettings:SecretKey", "integration-test-only-signing-key-not-for-use");
            builder.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppService>();
                services.AddSingleton<IWhatsAppService, TestWhatsAppService>();
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender, TestEmailSender>();
            });
        });
    }

    public HttpClient CreateClient() => _factory.CreateClient();

    public IServiceProvider Services => _factory.Services;

    internal TestEmailSender EmailSender =>
        Services.GetRequiredService<IEmailSender>() as TestEmailSender
        ?? throw new InvalidOperationException("Test email sender is not registered.");

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task EnsureDatabaseCreatedAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _databaseConnection.DisposeAsync();
    }
}

internal sealed class TestWhatsAppService : IWhatsAppService
{
    public Task<WhatsAppSendResult> SendTextMessageAsync(string to, string message)
    {
        throw new InvalidOperationException("Unexpected WhatsApp call in API integration tests.");
    }
}

internal sealed class TestEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Html)> Sent { get; } = new();

    public Task SendEmailAsync(string to, string subject, string htmlMessage, string display = "Campus Hostels")
    {
        Sent.Add((to, subject, htmlMessage));
        return Task.CompletedTask;
    }
}
