using CampusHostels.API.Application.Interfaces;

namespace CampusHostels.API.Application.BackgroundServices;

public sealed class AuthAuditRetentionService(
    IServiceScopeFactory scopeFactory,
    ILogger<AuthAuditRetentionService> logger) : BackgroundService
{
    private static readonly TimeSpan RetentionPeriod = TimeSpan.FromDays(90);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var auditService = scope.ServiceProvider.GetRequiredService<IAuthAuditService>();
                var deletedCount = await auditService.DeleteBeforeAsync(
                    DateTimeOffset.UtcNow - RetentionPeriod,
                    stoppingToken);

                if (deletedCount > 0)
                {
                    logger.LogInformation("Deleted {DeletedCount} expired authentication audit events.", deletedCount);
                }

                await Task.Delay(CleanupInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Authentication audit retention cleanup failed.");
                await Task.Delay(CleanupInterval, stoppingToken);
            }
        }
    }
}
