using CampusHostels.API.Application.Security;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace CampusHostels.API.Application.Services;

public class ManagerService : IManagerService
{
    private readonly ApplicationDbContext _db;
    private readonly IManagerTokenService _tokenService;
    private readonly ILogger<ManagerService> _logger;

    public ManagerService(ApplicationDbContext db, IManagerTokenService tokenService, ILogger<ManagerService> logger)
    {
        _db = db;
        _tokenService = tokenService;
        _logger = logger;
    }

    public async Task<ManagerAuthResponseDto> LoginAsync(ManagerLoginDto dto)
    {
        var normalizedUsername = dto.Username?.Trim().ToLowerInvariant() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(normalizedUsername))
        {
            throw new UnauthorizedAccessException("Username is required.");
        }

        var manager = await _db.Managers
            .Include(m => m.Functions)
            .FirstOrDefaultAsync(m => m.Username == normalizedUsername);

        if (manager is null)
        {
            throw new UnauthorizedAccessException("No manager account matches the provided username.");
        }

        if (!manager.IsActive)
        {
            throw new UnauthorizedAccessException("Manager account is inactive. Contact a Super Manager to reactivate it.");
        }

        if (manager.FailedLoginAttempts >= 5)
        {
            _logger.LogWarning("Locked out manager {Username} after {Attempts} failed attempts.", manager.Username, manager.FailedLoginAttempts);
            throw new UnauthorizedAccessException("This manager account has been locked due to multiple failed login attempts.");
        }

        if (!PasswordHasher.Verify(dto.Password, manager.PasswordHash, out var needsRehash))
        {
            manager.FailedLoginAttempts++;
            await _db.SaveChangesAsync();
            throw new UnauthorizedAccessException("Invalid password.");
        }

        var token = _tokenService.CreateToken(manager, out var expires);
        manager.LastLoginAt = DateTime.UtcNow;
        manager.FailedLoginAttempts = 0;
        if (needsRehash)
        {
            // Upgrade an old unsalted SHA-256 hash while we have the plain password in hand.
            manager.PasswordHash = PasswordHasher.Hash(dto.Password);
        }
        await _db.SaveChangesAsync();

        return new ManagerAuthResponseDto
        {
            Token = token,
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            Functions = GetEffectiveFunctions(manager),
            Expires = expires
        };
    }

    public async Task<ManagerProfileDto?> GetCurrentManagerAsync(Guid managerId)
    {
        var manager = await _db.Managers
            .Include(m => m.Functions)
            .FirstOrDefaultAsync(m => m.ManagerId == managerId);
        if (manager is null) return null;

        return new ManagerProfileDto
        {
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            PhoneNumber = manager.PhoneNumber,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            IsActive = manager.IsActive,
            Functions = GetEffectiveFunctions(manager)
        };
    }

    public async Task<(string Token, DateTime Expires)> ChangePasswordAsync(Guid managerId, ManagerChangePasswordDto dto)
    {
        var manager = await _db.Managers.FirstOrDefaultAsync(m => m.ManagerId == managerId);
        if (manager is null)
        {
            throw new UnauthorizedAccessException("Manager not found.");
        }

        if (!AccountService.VerifyPassword(dto.CurrentPassword, manager.PasswordHash))
        {
            throw new UnauthorizedAccessException("Current password is incorrect.");
        }

        manager.PasswordHash = AccountService.HashPassword(dto.NewPassword);
        manager.MustChangePassword = false;
        manager.LastPasswordChangeAt = DateTime.UtcNow;
        // Invalidate every other session when the password changes.
        manager.TokenVersion++;
        manager.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var token = _tokenService.CreateToken(manager, out var expires);
        return (token, expires);
    }

    public async Task<(ManagerProfileDto Profile, string TemporaryPassword)> ForcePasswordResetAsync(Guid managerId)
    {
        var manager = await _db.Managers
            .Include(m => m.Functions)
            .FirstOrDefaultAsync(m => m.ManagerId == managerId);
        if (manager is null)
        {
            throw new KeyNotFoundException("Manager not found.");
        }

        var temporaryPassword = GenerateTemporaryPassword();
        manager.PasswordHash = AccountService.HashPassword(temporaryPassword);
        manager.MustChangePassword = true;
        manager.FailedLoginAttempts = 0;
        manager.RefreshToken = null;
        manager.RefreshTokenExpiryTime = null;
        // Bump the token version so any existing JWT is rejected immediately.
        manager.TokenVersion++;
        manager.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return (new ManagerProfileDto
        {
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            PhoneNumber = manager.PhoneNumber,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            IsActive = manager.IsActive,
            Functions = GetEffectiveFunctions(manager)
        }, temporaryPassword);
    }

    public async Task<IReadOnlyList<FunctionType>> GetFunctionsAsync(Guid managerId)
    {
        var manager = await _db.Managers
            .Include(m => m.Functions)
            .FirstOrDefaultAsync(m => m.ManagerId == managerId);

        if (manager is null)
        {
            throw new KeyNotFoundException("Manager not found.");
        }

        return GetEffectiveFunctions(manager);
    }

    public async Task<ManagerProfileDto> SetFunctionsAsync(Guid managerId, IReadOnlyCollection<FunctionType> functions)
    {
        var invalidFunctions = functions
            .Where(function => function == FunctionType.None || !Enum.IsDefined(function))
            .Distinct()
            .ToList();

        if (invalidFunctions.Count > 0)
        {
            throw new ArgumentException("The function list contains an invalid function.");
        }

        var manager = await _db.Managers
            .Include(m => m.Functions)
            .FirstOrDefaultAsync(m => m.ManagerId == managerId);

        if (manager is null)
        {
            throw new KeyNotFoundException("Manager not found.");
        }

        var requestedFunctions = functions.Distinct().ToHashSet();
        manager.Functions.Clear();
        foreach (var function in requestedFunctions)
        {
            manager.Functions.Add(new ManagerFunction
            {
                ManagerId = manager.Id,
                Function = function
            });
        }

        manager.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return new ManagerProfileDto
        {
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            PhoneNumber = manager.PhoneNumber,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            IsActive = manager.IsActive,
            Functions = GetEffectiveFunctions(manager)
        };
    }

    public async Task<ManagerProfileDto> CreateManagerAsync(ManagerCreateDto dto)
    {
        var normalizedUsername = dto.Username?.Trim().ToLowerInvariant() ?? string.Empty;
        var normalizedEmail = dto.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var normalizedPhone = NormalizePhone(dto.PhoneNumber ?? string.Empty);

        var existing = await _db.Managers.FirstOrDefaultAsync(m =>
            m.Username == normalizedUsername || m.Email == normalizedEmail || m.PhoneNumber == normalizedPhone);
        if (existing != null)
        {
            if (existing.Username == normalizedUsername) throw new InvalidOperationException("A manager with this username already exists.");
            if (existing.Email == normalizedEmail) throw new InvalidOperationException("A manager with this email already exists.");
            throw new InvalidOperationException("A manager with this phone number already exists.");
        }

        if (!Enum.TryParse<ManagerTier>(dto.Tier, ignoreCase: true, out var tier))
        {
            tier = ManagerTier.Standard;
        }

        var manager = new Manager
        {
            FirstName = dto.FirstName,
            LastName = dto.LastName,
            Username = normalizedUsername,
            Email = normalizedEmail,
            PhoneNumber = normalizedPhone,
            PasswordHash = AccountService.HashPassword(dto.Password),
            Tier = tier,
            IsActive = true
        };

        _db.Managers.Add(manager);
        await _db.SaveChangesAsync();

        return new ManagerProfileDto
        {
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            PhoneNumber = manager.PhoneNumber,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            IsActive = manager.IsActive,
            Functions = new List<FunctionType>()
        };
    }

    public async Task<IReadOnlyList<ManagerProfileDto>> GetAllManagersAsync()
    {
        var managers = await _db.Managers
            .Include(m => m.Functions)
            .OrderBy(m => m.FirstName)
            .ThenBy(m => m.LastName)
            .ToListAsync();

        return managers.Select(manager => new ManagerProfileDto
        {
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            PhoneNumber = manager.PhoneNumber,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            IsActive = manager.IsActive,
            Functions = GetEffectiveFunctions(manager)
        }).ToList();
    }

    public async Task<IReadOnlyList<ManagerOwnerOptionDto>> GetActiveManagerOwnerOptionsAsync()
    {
        return await _db.Managers
            .Where(manager => manager.IsActive)
            .OrderBy(manager => manager.FirstName)
            .ThenBy(manager => manager.LastName)
            .Select(manager => new ManagerOwnerOptionDto
            {
                ManagerId = manager.ManagerId,
                FirstName = manager.FirstName,
                LastName = manager.LastName,
                Username = manager.Username
            })
            .ToListAsync();
    }

    public Task<bool> IsActiveManagerAsync(Guid managerId)
    {
        return _db.Managers.AnyAsync(manager => manager.ManagerId == managerId && manager.IsActive);
    }

    public Task<bool> CanManagePropertiesAsync(Guid managerId)
    {
        return _db.Managers.AnyAsync(manager =>
            manager.ManagerId == managerId &&
            manager.IsActive &&
            (manager.Tier == ManagerTier.Super || manager.Functions.Any(function =>
                function.IsActive && function.Function == FunctionType.ManageProperties)));
    }

    public Task<bool> CanManageUsersAsync(Guid managerId)
    {
        return _db.Managers.AnyAsync(manager =>
            manager.ManagerId == managerId &&
            manager.IsActive &&
            (manager.Tier == ManagerTier.Super || manager.Functions.Any(function =>
                function.IsActive && function.Function == FunctionType.ManageUsers)));
    }

    public Task<bool> CanViewAuthAuditAsync(Guid managerId, CancellationToken cancellationToken)
    {
        return _db.Managers.AnyAsync(manager =>
            manager.ManagerId == managerId &&
            manager.IsActive &&
            (manager.Tier == ManagerTier.Super || manager.Functions.Any(function =>
                function.IsActive && function.Function == FunctionType.ViewAuthAudit)),
            cancellationToken);
    }

    public async Task<ManagerProfileDto> UpdateManagerAsync(Guid managerId, ManagerUpdateDto dto)
    {
        var manager = await _db.Managers
            .Include(m => m.Functions)
            .FirstOrDefaultAsync(m => m.ManagerId == managerId);

        if (manager is null)
        {
            throw new KeyNotFoundException("Manager not found.");
        }

        var normalizedEmail = dto.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var normalizedPhone = NormalizePhone(dto.PhoneNumber ?? string.Empty);

        var existing = await _db.Managers.FirstOrDefaultAsync(m =>
            m.Id != manager.Id && (m.Email == normalizedEmail || m.PhoneNumber == normalizedPhone));
        if (existing != null)
        {
            if (existing.Email == normalizedEmail) throw new InvalidOperationException("A manager with this email already exists.");
            throw new InvalidOperationException("A manager with this phone number already exists.");
        }

        if (!Enum.TryParse<ManagerTier>(dto.Tier, ignoreCase: true, out var tier))
        {
            tier = ManagerTier.Standard;
        }

        var securityChanged = manager.Tier != tier || manager.IsActive != dto.IsActive;

        manager.FirstName = dto.FirstName;
        manager.LastName = dto.LastName;
        manager.Email = normalizedEmail;
        manager.PhoneNumber = normalizedPhone;
        manager.Tier = tier;
        manager.IsActive = dto.IsActive;
        manager.UpdatedAt = DateTime.UtcNow;
        if (securityChanged)
        {
            manager.TokenVersion++;
        }

        await _db.SaveChangesAsync();

        return new ManagerProfileDto
        {
            ManagerId = manager.ManagerId,
            Username = manager.Username,
            FirstName = manager.FirstName,
            LastName = manager.LastName,
            Email = manager.Email,
            PhoneNumber = manager.PhoneNumber,
            Tier = manager.Tier.ToString(),
            MustChangePassword = manager.MustChangePassword,
            IsActive = manager.IsActive,
            Functions = GetEffectiveFunctions(manager)
        };
    }

    private static IReadOnlyList<FunctionType> GetEffectiveFunctions(Manager manager)
    {
        if (manager.Tier == ManagerTier.Super)
        {
            return Enum.GetValues<FunctionType>()
                .Where(f => f != FunctionType.None)
                .ToList();
        }

        return manager.Functions
            .Where(f => f.IsActive && f.Function != FunctionType.None)
            .Select(f => f.Function)
            .ToList();
    }

    private static string GenerateTemporaryPassword(int length = 16)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var bytes = RandomNumberGenerator.GetBytes(length);
        var chars = new char[length];
        for (var i = 0; i < length; i++) chars[i] = alphabet[bytes[i] % alphabet.Length];
        return new string(chars);
    }

    private static string NormalizePhone(string phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var hasPlus = phone.Contains('+');
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (string.IsNullOrEmpty(digits)) return string.Empty;
        return hasPlus ? "+" + digits : digits;
    }
}
