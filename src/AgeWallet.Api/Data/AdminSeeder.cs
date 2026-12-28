using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using AgeWallet.Api.Entities;

namespace AgeWallet.Api.Data;

/// <summary>
/// Seeds the configured Admin user on startup if not already present.
/// </summary>
public static class AdminSeeder
{
    public static async Task SeedAsync(
        AppDbContext db,
        IPasswordHasher<User> passwordHasher,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var adminEmail = configuration["Admin:Email"];
        var adminPassword = configuration["Admin:Password"];

        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogWarning("Admin:Email or Admin:Password is not configured. Skipping Admin seeding.");
            return;
        }

        var normalizedEmail = adminEmail.Trim().ToLowerInvariant();
        var existingUser = await db.Users
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (existingUser is not null)
        {
            if (existingUser.Role != UserRoles.Admin)
            {
                logger.LogError(
                    "Admin seeding skipped: email '{Email}' already belongs to a user with role '{Role}'.",
                    normalizedEmail,
                    existingUser.Role);
            }

            return;
        }

        var admin = new User
        {
            Email = normalizedEmail,
            FullName = "System Admin",
            Role = UserRoles.Admin,
            CreatedAt = DateTime.UtcNow
        };
        admin.PasswordHash = passwordHasher.HashPassword(admin, adminPassword);

        db.Users.Add(admin);
        await db.SaveChangesAsync(cancellationToken);
    }
}
