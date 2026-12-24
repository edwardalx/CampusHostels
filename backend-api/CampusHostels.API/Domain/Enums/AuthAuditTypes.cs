namespace CampusHostels.API.Domain.Enums;

public enum AuthAuditActorType
{
    Customer,
    Manager,
    Unknown
}

public enum AuthAuditAction
{
    Login,
    Logout,
    PasswordReset
}

public enum AuthAuditOutcome
{
    Success,
    Failure
}

public enum AuthAuditMethod
{
    Password,
    Google,
    BearerToken
}
