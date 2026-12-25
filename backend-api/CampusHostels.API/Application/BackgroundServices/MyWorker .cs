using Microsoft.Extensions.Hosting;
namespace CampusHostels.API.Application.BackgroundServices;
public class MyWorker : BackgroundService
{
    private readonly ILogger<MyWorker> _logger;
     public MyWorker( ILogger<MyWorker> logger)
        {
            _logger = logger;
        }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogDebug("MyWorker heartbeat at {Timestamp}.", DateTime.UtcNow);

            await Task.Delay(5000, stoppingToken);
        }
    }
}