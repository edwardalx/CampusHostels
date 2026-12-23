using System;
using System.Net.Http;
using System.Threading.Tasks;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
        });
    }

    public HttpClient CreateClient() => _factory.CreateClient();

    public IServiceProvider Services => _factory.Services;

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
