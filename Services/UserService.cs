using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>One row of the users list. The signature image itself is not loaded here.</summary>
public sealed record UserRow(
    int UserId, string FullName, string Email, int RoleId, string RoleName,
    bool IsActive, bool HasSignature, bool HasPassword, DateTime? LastLoginAt, byte[] RowVersion, int? LocationId);

/// <summary>The values edited on the user form.</summary>
public sealed class UserEdit
{
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public int RoleId { get; set; }
    public int? LocationId { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[]? RowVersion { get; set; }
    public byte[]? SignatureImage { get; set; }
    public bool SignatureChanged { get; set; }
    public string? NewPassword { get; set; }
}

public sealed class UserService(IDbContextFactory<ErbDbContext> factory)
{
    public const int MinPasswordLength = 8;
    public const int MaxSignatureBytes = 500_000;
    private readonly PasswordHasher<User> _hasher = new();

    public async Task<List<UserRow>> GetUsersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking()
            .OrderBy(u => u.FullName)
            .Select(u => new UserRow(
                u.UserId, u.FullName, u.Email, u.RoleId, u.Role.RoleName,
                u.IsActive, u.SignatureImage != null, u.PasswordHash != null, u.LastLoginAt, u.RowVersion, u.LocationId))
            .ToListAsync();
    }

    public async Task<byte[]?> GetSignatureAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => u.SignatureImage)
            .FirstOrDefaultAsync();
    }

    public async Task<Result> SaveAsync(UserEdit input)
    {
        var name = (input.FullName ?? "").Trim();
        var email = (input.Email ?? "").Trim().ToLowerInvariant();
        var password = input.NewPassword;

        if (name.Length == 0) return Result.Fail("The full name is required.");
        if (!email.Contains('@') || email.Length < 5) return Result.Fail("Enter a valid email address.");
        if (input.RoleId <= 0) return Result.Fail("Choose a role.");
        if (input.UserId == 0 && string.IsNullOrEmpty(password)) return Result.Fail("A password is required for a new user.");
        if (!string.IsNullOrEmpty(password) && password.Length < MinPasswordLength)
            return Result.Fail($"The password must have at least {MinPasswordLength} characters.");
        if (input.SignatureChanged && input.SignatureImage is { Length: > MaxSignatureBytes })
            return Result.Fail("The signature image must be under 500 KB.");

        if (HrRules.IsNoLogin(email) && !string.IsNullOrEmpty(password))
            return Result.Fail("This employee has no email. Enter their real email address before you set a password.");

        await using var db = await factory.CreateDbContextAsync();
        User entity;
        if (input.UserId == 0)
        {
            if (await db.Users.AnyAsync(u => u.Email == email))
                return Result.Fail("A user with this email already exists.");
            entity = new User();
            db.Users.Add(entity);
        }
        else
        {
            var existing = await db.Users.FindAsync(input.UserId);
            if (existing is null) return Result.Fail("This user no longer exists.");
            entity = existing;
            db.Entry(entity).Property(u => u.RowVersion).OriginalValue = input.RowVersion!;

            // Never leave the system without an active administrator.
            var adminRoleId = await db.Roles.Where(r => r.RoleName == "Administrator")
                .Select(r => (int?)r.RoleId).FirstOrDefaultAsync();
            if (adminRoleId is int adminId && entity.RoleId == adminId && entity.IsActive
                && (input.RoleId != adminId || !input.IsActive))
            {
                var otherAdmins = await db.Users.CountAsync(u => u.RoleId == adminId && u.IsActive && u.UserId != entity.UserId);
                if (otherAdmins == 0)
                    return Result.Fail("This is the last active administrator. Make another user an administrator first.");
            }
        }

        entity.FullName = name;
        entity.Email = email;
        entity.RoleId = input.RoleId;
        entity.LocationId = input.LocationId;
        entity.IsActive = input.IsActive;

        if (input.SignatureChanged) entity.SignatureImage = input.SignatureImage;

        if (!string.IsNullOrEmpty(password))
        {
            entity.PasswordHash = _hasher.HashPassword(entity, password);
            entity.FailedLoginCount = 0;
            entity.LockoutEnd = null;
        }

        return await db.TrySaveAsync();
    }
}
