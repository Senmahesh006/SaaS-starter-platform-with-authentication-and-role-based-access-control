using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SaasStarter.Data;
using SaasStarter.Models;

namespace SaasStarter.Tests;

public class AuthFlowTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _factory;
    public AuthFlowTests(AppFactory factory) => _factory = factory;

    private async Task<string> CreateUserAsync(string email, bool confirmed = true)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = confirmed, FullName = "Flow " + email };
        Assert.True((await users.CreateAsync(user, BrowserExtensions.Password)).Succeeded);
        await users.AddToRoleAsync(user, Roles.Member);
        return user.Id;
    }

    [Theory]
    [InlineData("admin@saasstarter.com")]
    [InlineData("manager@saasstarter.com")]
    [InlineData("member@saasstarter.com")]
    public async Task Seeded_accounts_log_in_and_out_with_audit(string email)
    {
        var client = await _factory.LoggedInAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Dashboard")).StatusCode);

        var logout = await client.PostFormAsync("/Dashboard", "/Identity/Account/Logout", new());
        Assert.True(logout.IsLoginRedirect());
        Assert.True((await client.GetAsync("/Dashboard")).IsLoginRedirect());

        var id = await _factory.UserIdAsync(email);
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == id && a.Action == AuditActions.Login)));
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == id && a.Action == AuditActions.Logout)));
        Assert.True(await _factory.WithDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == id && n.Title.Contains("sign-in"))));
    }

    [Fact]
    public async Task Seeded_roles_and_team_are_correct()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var team = await db.Teams.SingleAsync(t => t.Name == "Sales Team");
        var admin = await users.FindByEmailAsync("admin@saasstarter.com");
        var manager = await users.FindByEmailAsync("manager@saasstarter.com");
        var member = await users.FindByEmailAsync("member@saasstarter.com");

        Assert.Equal(new[] { Roles.Admin }, await users.GetRolesAsync(admin!));
        Assert.Equal(new[] { Roles.Manager }, await users.GetRolesAsync(manager!));
        Assert.Equal(new[] { Roles.Member }, await users.GetRolesAsync(member!));
        Assert.Equal(manager!.Id, team.ManagerId);
        Assert.Equal(team.Id, manager.TeamId);
        Assert.Equal(team.Id, member!.TeamId);
        Assert.Null(admin!.TeamId);
    }

    [Fact]
    public async Task Five_failed_logins_lock_the_account()
    {
        var id = await CreateUserAsync("lockme@test.local");
        var client = _factory.CreateBrowser();

        for (var i = 1; i <= 4; i++)
        {
            var res = await client.LoginAsync("lockme@test.local", "Wrong@12345");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
        var fifth = await client.LoginAsync("lockme@test.local", "Wrong@12345");
        Assert.Contains("/Identity/Account/Lockout", fifth.Headers.Location?.ToString());

        // Even the right password is refused while locked.
        var correct = await client.LoginAsync("lockme@test.local");
        Assert.Contains("/Identity/Account/Lockout", correct.Headers.Location?.ToString());

        var lockoutEnd = await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == id).Select(u => u.LockoutEnd).SingleAsync());
        Assert.NotNull(lockoutEnd);
        Assert.InRange((lockoutEnd!.Value - DateTimeOffset.UtcNow).TotalMinutes, 14, 15.1);

        Assert.Equal(5, await _factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.UserId == id && a.Action == AuditActions.LoginFailed && a.Details == "Invalid password")));
        Assert.Equal(1, await _factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.UserId == id && a.Action == AuditActions.Lockout)));
    }

    [Fact]
    public async Task Failed_login_for_unknown_email_is_audited()
    {
        var res = await _factory.CreateBrowser().LoginAsync("nobody@test.local", "Wrong@12345");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == AuditActions.LoginFailed && a.Details!.Contains("nobody@test.local"))));
    }

    [Fact]
    public async Task Registration_requires_email_confirmation_and_assigns_member()
    {
        var client = _factory.CreateBrowser();
        var res = await client.PostFormAsync("/Identity/Account/Register", "/Identity/Account/Register", new()
        {
            ["Input.FullName"] = "New Signup",
            ["Input.Email"] = "signup@test.local",
            ["Input.Password"] = "Signup@123",
            ["Input.ConfirmPassword"] = "Signup@123"
        });
        Assert.Contains("RegisterConfirmation", res.Headers.Location?.ToString());

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync("signup@test.local");
            Assert.NotNull(user);
            Assert.False(user!.EmailConfirmed);
            Assert.True(user.IsActive);
            Assert.Equal(new[] { Roles.Member }, await users.GetRolesAsync(user));
        }

        // Not confirmed yet: login refused with an explanation.
        var early = await client.LoginAsync("signup@test.local", "Signup@123");
        Assert.Equal(HttpStatusCode.OK, early.StatusCode);
        Assert.Contains("confirm your email", await early.Content.ReadAsStringAsync());

        // Follow the emailed link.
        var link = CapturingEmailSender.ExtractLink(_factory.Emails.Last("signup@test.local", "Confirm"));
        var confirm = await client.GetAsync(new Uri(link).PathAndQuery);
        Assert.Contains("Email confirmed", await confirm.Content.ReadAsStringAsync());

        var login = await client.LoginAsync("signup@test.local", "Signup@123");
        Assert.Contains("/Dashboard", login.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Password_rules_are_enforced()
    {
        async Task<string> TryRegister(string email, string password)
        {
            var client = _factory.CreateBrowser();
            var res = await client.PostFormAsync("/Identity/Account/Register", "/Identity/Account/Register", new()
            {
                ["Input.FullName"] = "Rules Test", ["Input.Email"] = email,
                ["Input.Password"] = password, ["Input.ConfirmPassword"] = password
            });
            return res.StatusCode == HttpStatusCode.Redirect ? "ok" : await res.Content.ReadAsStringAsync();
        }

        Assert.Contains("at least 8 characters", await TryRegister("r1@test.local", "Ab1!"));
        Assert.Contains("uppercase", await TryRegister("r2@test.local", "abcdefg1!"));
        Assert.Contains("lowercase", await TryRegister("r3@test.local", "ABCDEFG1!"));
        Assert.Contains("digit", await TryRegister("r4@test.local", "Abcdefgh!"));
        Assert.Contains("symbol", await TryRegister("r5@test.local", "Abcdefgh1"));
        Assert.Equal("ok", await TryRegister("r6@test.local", "Abcdefg1!"));
    }

    [Fact]
    public async Task Invited_user_registers_and_joins_team_as_member()
    {
        var salesTeam = await _factory.TeamIdAsync("Sales Team");
        var manager = await _factory.LoggedInAsync("manager@saasstarter.com");

        var invite = await manager.PostFormAsync("/Team/Invite", $"/Team/Invite?teamId={salesTeam}", new() { ["Email"] = "invitee@test.local" });
        Assert.Equal(HttpStatusCode.Redirect, invite.StatusCode);

        var link = CapturingEmailSender.ExtractLink(_factory.Emails.Last("invitee@test.local", "invited"));
        var path = new Uri(link).PathAndQuery;
        Assert.Contains("invite=", path);

        var guest = _factory.CreateBrowser();
        var page = await guest.GetStringAsync(path);
        Assert.Contains("Join Sales Team", page);

        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["invite"]!;

        // Using a different email than the invitation is rejected.
        var wrong = await guest.PostFormAsync(path, path, new()
        {
            ["Invite"] = token, ["Input.FullName"] = "Wrong Email", ["Input.Email"] = "someone-else@test.local",
            ["Input.Password"] = "Invitee@123", ["Input.ConfirmPassword"] = "Invitee@123"
        });
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Null(await _factory.WithDbAsync(db => db.Users.FirstOrDefaultAsync(u => u.Email == "someone-else@test.local")));

        var res = await guest.PostFormAsync(path, path, new()
        {
            ["Invite"] = token, ["Input.FullName"] = "Invited Person", ["Input.Email"] = "invitee@test.local",
            ["Input.Password"] = "Invitee@123", ["Input.ConfirmPassword"] = "Invitee@123"
        });
        Assert.Contains("/Identity/Account/Login", res.Headers.Location?.ToString());

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync("invitee@test.local");
            Assert.Equal(salesTeam, user!.TeamId);
            Assert.True(user.EmailConfirmed);
            Assert.Equal(new[] { Roles.Member }, await users.GetRolesAsync(user));
        }
        Assert.Equal(InvitationStatus.Accepted, await _factory.WithDbAsync(db =>
            db.Invitations.Where(i => i.Email == "invitee@test.local").Select(i => i.Status).SingleAsync()));

        // The link cannot be reused.
        var reuse = await _factory.CreateBrowser().GetStringAsync(path);
        Assert.Contains("invalid or has expired", reuse);

        // Invited user can sign in straight away.
        Assert.Contains("/Dashboard", (await _factory.CreateBrowser().LoginAsync("invitee@test.local", "Invitee@123")).Headers.Location?.ToString());
    }

    [Fact]
    public async Task Forgot_and_reset_password()
    {
        await CreateUserAsync("forgot@test.local");
        var client = _factory.CreateBrowser();

        var res = await client.PostFormAsync("/Identity/Account/ForgotPassword", "/Identity/Account/ForgotPassword", new() { ["Email"] = "forgot@test.local" });
        Assert.Contains("ForgotPasswordConfirmation", res.Headers.Location?.ToString());

        var link = new Uri(CapturingEmailSender.ExtractLink(_factory.Emails.Last("forgot@test.local", "Reset")));
        var code = System.Web.HttpUtility.ParseQueryString(link.Query)["code"]!;

        var reset = await client.PostFormAsync(link.PathAndQuery, "/Identity/Account/ResetPassword", new()
        {
            ["Input.Email"] = "forgot@test.local", ["Input.Code"] = code,
            ["Input.Password"] = "Changed@456", ["Input.ConfirmPassword"] = "Changed@456"
        });
        Assert.Contains("ResetPasswordConfirmation", reset.Headers.Location?.ToString());

        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync("forgot@test.local")).StatusCode); // old password fails
        Assert.Contains("/Dashboard", (await client.LoginAsync("forgot@test.local", "Changed@456")).Headers.Location?.ToString());

        var id = await _factory.UserIdAsync("forgot@test.local");
        Assert.True(await _factory.WithDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == id && n.Title.Contains("password"))));
    }

    [Fact]
    public void Reset_tokens_last_one_hour_and_confirmation_tokens_longer()
    {
        var reset = _factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionTokenProviderOptions>>().Value;
        var confirm = _factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Services.EmailConfirmationTokenProviderOptions>>().Value;
        Assert.Equal(TimeSpan.FromHours(1), reset.TokenLifespan);
        Assert.True(confirm.TokenLifespan > TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task Change_password_notifies_and_audits()
    {
        var id = await CreateUserAsync("changer@test.local");
        var client = await _factory.LoggedInAsync("changer@test.local");
        var res = await client.PostFormAsync("/Profile/ChangePassword", "/Profile/ChangePassword", new()
        {
            ["Input.OldPassword"] = BrowserExtensions.Password,
            ["Input.NewPassword"] = "Brand@New9", ["Input.ConfirmPassword"] = "Brand@New9"
        });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == id && a.Action == AuditActions.PasswordChanged)));
        Assert.Contains(_factory.Emails.Sent, e => e.To == "changer@test.local" && e.Subject.Contains("password"));
    }

    [Fact]
    public async Task Auth_cookie_is_secure_httponly_and_session_scoped()
    {
        await CreateUserAsync("cookie@test.local");
        var client = _factory.CreateBrowser();
        var res = await client.LoginAsync("cookie@test.local");
        var cookie = res.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("SaasStarter.Auth="));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires", cookie, StringComparison.OrdinalIgnoreCase); // not "remember me": browser-session cookie

        var remember = _factory.CreateBrowser();
        var res2 = await remember.PostFormAsync("/Identity/Account/Login", "/Identity/Account/Login", new()
        {
            ["Input.Email"] = "cookie@test.local", ["Input.Password"] = BrowserExtensions.Password, ["Input.RememberMe"] = "true"
        });
        var persistent = res2.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("SaasStarter.Auth="));
        Assert.Contains("expires", persistent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Audit_log_is_insert_only()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entry = new AuditLog { Action = "Test", Details = "original" };
        db.AuditLogs.Add(entry);
        await db.SaveChangesAsync();

        entry.Details = "tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        db.AuditLogs.Remove(await db.AuditLogs.SingleAsync(a => a.Id == entry.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
