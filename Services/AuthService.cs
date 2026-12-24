using System.Security.Claims;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ErbWeb.Services;

public sealed record AuthInfo(int UserId, string FullName, string Email, string RoleName, bool IsActive);

public sealed class AuthService(IDbContextFactory<ErbDbContext> factory, IMemoryCache cache)
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutTime = TimeSpan.FromMinutes(15);
    private readonly PasswordHasher<User> _hasher = new();

    public sealed record LoginResult(bool Success, string? Error, ClaimsPrincipal? Principal);

    public async Task<LoginResult> SignInAsync(string? email, string? password)
    {
        const string invalid = "Invalid email or password.";
        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0 || string.IsNullOrEmpty(password)) return new(false, invalid, null);

        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Email == email);

        if (user is null || !user.IsActive || string.IsNullOrEmpty(user.PasswordHash))
            return new(false, invalid, null);

        if (user.LockoutEnd is DateTime until && until > DateTime.UtcNow)
            return new(false, "Too many failed attempts. Try again in a few minutes.", null);

        var check = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (check == PasswordVerificationResult.Failed)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedAttempts)
            {
                user.LockoutEnd = DateTime.UtcNow.Add(LockoutTime);
                user.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync();
            return new(false, invalid, null);
        }

        if (check == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = _hasher.HashPassword(user, password);

        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var info = new AuthInfo(user.UserId, user.FullName, user.Email, user.Role.RoleName, user.IsActive);
        return new(true, null, CreatePrincipal(info));
    }

    /// <summary>Used on every request to confirm the user is still active and has the current role.</summary>
    public async Task<ClaimsPrincipal?> BuildPrincipalAsync(int userId)
    {
        var info = await cache.GetOrCreateAsync($"auth-user-{userId}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            await using var db = await factory.CreateDbContextAsync();
            return await db.Users.AsNoTracking()
                .Where(u => u.UserId == userId)
                .Select(u => new AuthInfo(u.UserId, u.FullName, u.Email, u.Role.RoleName, u.IsActive))
                .FirstOrDefaultAsync();
        });

        return info is { IsActive: true } ? CreatePrincipal(info) : null;
    }

    /// <summary>Lets a signed-in user change their own password. The current password must be correct.</summary>
    public async Task<Result> ChangePasswordAsync(int userId, string? current, string? newPassword)
    {
        if (string.IsNullOrEmpty(current)) return Result.Fail("Enter your current password.");
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < UserService.MinPasswordLength)
            return Result.Fail($"The new password must have at least {UserService.MinPasswordLength} characters.");
        if (newPassword == current) return Result.Fail("The new password must be different from the current one.");

        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserId == userId && u.IsActive);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash))
            return Result.Fail("This account cannot change its password here. Ask an administrator.");

        if (user.LockoutEnd is DateTime until && until > DateTime.UtcNow)
            return Result.Fail("Too many failed attempts. Try again in a few minutes.");

        if (_hasher.VerifyHashedPassword(user, user.PasswordHash, current) == PasswordVerificationResult.Failed)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedAttempts)
            {
                user.LockoutEnd = DateTime.UtcNow.Add(LockoutTime);
                user.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync();
            return Result.Fail("The current password is not correct.");
        }

        user.PasswordHash = _hasher.HashPassword(user, newPassword);
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        return await db.TrySaveAsync();
    }

    private static ClaimsPrincipal CreatePrincipal(AuthInfo info)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, info.UserId.ToString()),
            new(ClaimTypes.Name, info.FullName),
            new(ClaimTypes.Email, info.Email),
            new(ClaimTypes.Role, info.RoleName)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }
}
