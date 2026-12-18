using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Models;

namespace SaasStarter.Data;

public static class DbSeeder
{
    public const string TestPassword = "Test@12345";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbSeeder));

        await db.Database.MigrateAsync();

        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        await SeedSettingsAsync(db);

        var config = sp.GetRequiredService<IConfiguration>();
        if (!config.GetValue("Seed:TestAccounts", true))
            return;

        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await EnsureUserAsync(userManager, logger, "admin@saasstarter.com", "System Admin", Roles.Admin);
        var manager = await EnsureUserAsync(userManager, logger, "manager@saasstarter.com", "Morgan Manager", Roles.Manager);
        var member = await EnsureUserAsync(userManager, logger, "member@saasstarter.com", "Casey Member", Roles.Member);

        var team = await db.Teams.FirstOrDefaultAsync(t => t.Name == "Sales Team");
        if (team == null)
        {
            team = new Team { Name = "Sales Team", ManagerId = manager.Id };
            db.Teams.Add(team);
            await db.SaveChangesAsync();
            manager.TeamId = team.Id;
            member.TeamId = team.Id;
            await userManager.UpdateAsync(manager);
            await userManager.UpdateAsync(member);
            logger.LogInformation("Seeded team 'Sales Team'.");
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(UserManager<ApplicationUser> userManager, ILogger logger,
        string email, string fullName, string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user != null) return user;

        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            IsActive = true
        };
        var result = await userManager.CreateAsync(user, TestPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Failed to seed {email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");

        await userManager.AddToRoleAsync(user, role);
        logger.LogInformation("Seeded test account {Email} ({Role}).", email, role);
        return user;
    }

    private static async Task SeedSettingsAsync(ApplicationDbContext db)
    {
        var defaults = new Dictionary<string, string>
        {
            [SettingKeys.CompanyName] = "SaasStarter",
            [SettingKeys.LogoUrl] = "",
            [SettingKeys.DefaultRole] = Roles.Member,
            [SettingKeys.PasswordMinLength] = "8",
            [SettingKeys.PasswordRequireUppercase] = "true",
            [SettingKeys.PasswordRequireLowercase] = "true",
            [SettingKeys.PasswordRequireDigit] = "true",
            [SettingKeys.PasswordRequireSymbol] = "true",
        };

        var existing = await db.SystemSettings.Select(s => s.Key).ToListAsync();
        foreach (var (key, value) in defaults.Where(d => !existing.Contains(d.Key)))
            db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });

        await db.SaveChangesAsync();
    }
}
