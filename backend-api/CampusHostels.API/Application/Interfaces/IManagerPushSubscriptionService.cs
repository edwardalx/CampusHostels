namespace CampusHostels.API.Application.Interfaces;

public interface IManagerPushSubscriptionService
{
    Task<bool> SubscribeAsync(Guid managerId, string endpoint, string p256dh, string auth, CancellationToken cancellationToken);
    Task UnsubscribeAsync(Guid managerId, string endpoint, CancellationToken cancellationToken);
}
