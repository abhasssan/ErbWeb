using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>
/// Creates the built-in roles and, on a brand new database, the first administrator.
/// Set Seed:AdminEmail and Seed:AdminPassword in user secrets before the first run.
/// </summary>
public static class DbSeeder
{
    // Administrator runs the system (users, roles, setup) and is never an approval-step role.
    // The other roles are the ones used in the approval routes and by the finance and procurement staff.
    private static readonly string[] BuiltInRoles =
        ["Administrator", "Finance Officer", "Procurement Officer", "Budget Approver", "Project Manager", "Admin Manager", "Staff", "Store Keeper"];

    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        try
        {
            using var scope = services.CreateScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ErbDbContext>>();
            await using var db = await factory.CreateDbContextAsync();

            var existing = await db.Roles.Select(r => r.RoleName).ToListAsync();
            foreach (var name in BuiltInRoles.Where(n => !existing.Contains(n, StringComparer.OrdinalIgnoreCase)))
                db.Roles.Add(new Role { RoleName = name });
            await db.SaveChangesAsync();

            if (!await db.ProcurementMethods.AnyAsync())
            {
                // name, minimum quotations
                (string Name, byte Quotations)[] methods =
                [
                    ("Direct Purchase", 0), ("Three Quotations", 3), ("RFQ", 3), ("Open Tender", 3),
                    ("Restricted Tender", 3), ("Sole Source", 0), ("Emergency", 0)
                ];
                foreach (var (name, quotations) in methods)
                    db.ProcurementMethods.Add(new ProcurementMethod { MethodName = name, MinQuotations = quotations, IsActive = true });
                await db.SaveChangesAsync();
            }

            if (await db.Users.AnyAsync()) return;

            var email = config["Seed:AdminEmail"]?.Trim().ToLowerInvariant();
            var password = config["Seed:AdminPassword"];
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            {
                logger.LogWarning("No users exist and Seed:AdminEmail / Seed:AdminPassword are not set, so no administrator was created.");
                return;
            }

            var adminRole = await db.Roles.FirstAsync(r => r.RoleName == "Administrator");
            var admin = new User
            {
                FullName = "System Administrator",
                Email = email,
                RoleId = adminRole.RoleId,
                IsActive = true
            };
            admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, password);
            db.Users.Add(admin);
            await db.SaveChangesAsync();
            logger.LogInformation("First administrator {Email} created.", email);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Seeding failed. Check the ConnectionStrings:Erb setting and that the ERB6 schema script has been run.");
        }
    }
}
