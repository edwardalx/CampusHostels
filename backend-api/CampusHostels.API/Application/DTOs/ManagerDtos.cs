using System.ComponentModel.DataAnnotations;
using CampusHostels.API.Domain.Enums;

namespace CampusHostels.API.Application.DTOs;

public class ManagerLoginDto
{
    [Required]
    public string Username { get; set; } = string.Empty;
    [Required]
    public string Password { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

public class ManagerAuthResponseDto
{
    public string Token { get; set; } = string.Empty;
    public Guid ManagerId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Tier { get; set; } = string.Empty;
    public bool MustChangePassword { get; set; }
    public IReadOnlyList<FunctionType> Functions { get; set; } = new List<FunctionType>();
    public DateTime Expires { get; set; }
}

public class ManagerProfileDto
{
    public Guid ManagerId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Tier { get; set; } = string.Empty;
    public bool MustChangePassword { get; set; }
    public bool IsActive { get; set; }
    public IReadOnlyList<FunctionType> Functions { get; set; } = new List<FunctionType>();
}

public class ManagerOwnerOptionDto
{
    public Guid ManagerId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
}

public class ManagerUpdateDto
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
    [Required]
    public string PhoneNumber { get; set; } = string.Empty;
    // "Standard" or "Super". Only reachable by an existing Super Manager, so both are trusted choices.
    public string Tier { get; set; } = "Standard";
    public bool IsActive { get; set; } = true;
}

public class ManagerFunctionsUpdateDto
{
    public List<FunctionType> Functions { get; set; } = [];
}

public class ManagerChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = string.Empty;
    [Required]
    [MinLength(8)]
    public string NewPassword { get; set; } = string.Empty;
}

public class SendTestEmailDto
{
    [Required]
    [EmailAddress]
    public string To { get; set; } = string.Empty;

    // "generic" (default), "password-reset", or "payment"
    public string? Template { get; set; }
}

public class ManagerCreateDto
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    [Required]
    public string Username { get; set; } = string.Empty;
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
    [Required]
    public string PhoneNumber { get; set; } = string.Empty;
    [Required]
    [MinLength(8)]
    public string Password { get; set; } = string.Empty;
    // "Standard" or "Super". Only reachable by an existing Super Manager, so both are trusted choices.
    public string Tier { get; set; } = "Standard";
}
