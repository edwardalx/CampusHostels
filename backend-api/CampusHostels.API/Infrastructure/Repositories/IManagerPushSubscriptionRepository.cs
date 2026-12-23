namespace CampusHostels.API.Infrastructure.Repositories;

public interface IManagerPushSubscriptionRepository
{
    Task<bool> UpsertAsync(Guid managerId, string endpoint, string p256dh, string auth, int maxSubscriptions, CancellationToken cancellationToken);
    Task RemoveAsync(Guid managerId, string endpoint, CancellationToken cancellationToken);
}
