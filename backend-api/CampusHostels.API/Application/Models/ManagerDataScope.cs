namespace CampusHostels.API.Application.Models;

public sealed record ManagerDataScope(Guid ManagerId, bool IsSuperManager, Guid? RequestedOwnerId = null)
{
    public Guid? OwnerManagerId => IsSuperManager ? RequestedOwnerId : ManagerId;
}
