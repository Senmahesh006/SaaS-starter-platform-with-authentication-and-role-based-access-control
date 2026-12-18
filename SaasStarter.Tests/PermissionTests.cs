using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SaasStarter.Models;

namespace SaasStarter.Tests;

public enum Expect { Allow, Deny }

/// <summary>Every page, requested by each of the three seeded accounts, must be allowed or denied as specified.</summary>
public class PermissionMatrixTests : IClassFixture<AppFactory>
{
    private const string Admin = "admin@saasstarter.com";
    private const string Manager = "manager@saasstarter.com";
    private const string Member = "member@saasstarter.com";

    private readonly AppFactory _factory;
    public PermissionMatrixTests(AppFactory factory) => _factory = factory;

    public static IEnumerable<object[]> Matrix => new List<object[]>
    {
        //            page                          Admin         Manager       Member
        new object[] { "/Dashboard",                Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Profile",                  Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Profile/ChangePassword",   Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Profile/TwoFactor",        Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Profile/EnableAuthenticator", Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Profile/LoginHistory",     Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Notifications",            Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Activity",                 Expect.Allow, Expect.Allow, Expect.Allow },
        new object[] { "/Team",                     Expect.Allow, Expect.Allow, Expect.Deny },
        new object[] { "/Team/Invite",              Expect.Allow, Expect.Allow, Expect.Deny },
        new object[] { "/Team/Reports",             Expect.Allow, Expect.Allow, Expect.Deny },
        new object[] { "/Admin/Users",              Expect.Allow, Expect.Deny,  Expect.Deny },
        new object[] { "/Admin/Users/Details/{member}", Expect.Allow, Expect.Deny, Expect.Deny },
        new object[] { "/Admin/Teams",              Expect.Allow, Expect.Deny,  Expect.Deny },
        new object[] { "/Admin/Teams/Edit/{sales}", Expect.Allow, Expect.Deny,  Expect.Deny },
        new object[] { "/Admin/Settings",           Expect.Allow, Expect.Deny,  Expect.Deny },
        new object[] { "/Admin/Billing",            Expect.Allow, Expect.Deny,  Expect.Deny },
        new object[] { "/Admin/AuditLog",           Expect.Allow, Expect.Deny,  Expect.Deny },
    };

    private async Task<string> ResolveAsync(string page) => page
        .Replace("{member}", await _factory.UserIdAsync(Member))
        .Replace("{sales}", (await _factory.TeamIdAsync("Sales Team")).ToString());

    [Theory, MemberData(nameof(Matrix))]
    public async Task Each_role_gets_expected_access(string page, Expect admin, Expect manager, Expect member)
    {
        var url = await ResolveAsync(page);
        foreach (var (email, expected) in new[] { (Admin, admin), (Manager, manager), (Member, member) })
        {
            var client = await _factory.LoggedInAsync(email);
            var res = await client.GetAsync(url);
            if (expected == Expect.Allow)
                Assert.True(res.StatusCode == HttpStatusCode.OK, $"{email} should be allowed {url} but got {(int)res.StatusCode} {res.Headers.Location}");
            else
                Assert.True(res.IsAccessDenied(), $"{email} should be denied {url} but got {(int)res.StatusCode} {res.Headers.Location}");
        }
    }

    [Theory, MemberData(nameof(Matrix))]
    public async Task Anonymous_is_sent_to_login(string page, Expect admin, Expect manager, Expect member)
    {
        var res = await _factory.CreateBrowser().GetAsync(await ResolveAsync(page));
        Assert.True(res.IsLoginRedirect(),
            $"Anonymous {page} (roles: {admin}/{manager}/{member}) got {(int)res.StatusCode} {res.Headers.Location}");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Identity/Account/Login")]
    [InlineData("/Identity/Account/Register")]
    [InlineData("/Identity/Account/ForgotPassword")]
    [InlineData("/Identity/Account/AccessDenied")]
    public async Task Public_pages_are_open(string page)
    {
        var res = await _factory.CreateBrowser().GetAsync(page);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Sidebar_only_shows_items_for_the_role()
    {
        const string adminLink = "href=\"/Admin/Users\"";
        const string teamLink = "href=\"/Team/Invite\"";

        var member = await (await _factory.LoggedInAsync(Member)).GetStringAsync("/Dashboard");
        Assert.DoesNotContain(adminLink, member);
        Assert.DoesNotContain(teamLink, member);

        var manager = await (await _factory.LoggedInAsync(Manager)).GetStringAsync("/Dashboard");
        Assert.Contains(teamLink, manager);
        Assert.DoesNotContain(adminLink, manager);

        var admin = await (await _factory.LoggedInAsync(Admin)).GetStringAsync("/Dashboard");
        Assert.Contains(teamLink, admin);
        Assert.Contains(adminLink, admin);
    }

    [Fact]
    public async Task Access_denied_is_audited()
    {
        var memberId = await _factory.UserIdAsync(Member);
        var before = await _factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.UserId == memberId && a.Action == AuditActions.AccessDenied));

        var client = await _factory.LoggedInAsync(Member);
        Assert.True((await client.GetAsync("/Admin/Settings")).IsAccessDenied());

        var entry = await _factory.WithDbAsync(db => db.AuditLogs
            .Where(a => a.UserId == memberId && a.Action == AuditActions.AccessDenied)
            .OrderByDescending(a => a.Id).FirstAsync());
        var after = await _factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.UserId == memberId && a.Action == AuditActions.AccessDenied));
        Assert.Equal(before + 1, after);
        Assert.Contains("/Admin/Settings", entry.Details);
    }
}

/// <summary>Server-side enforcement of handlers (POSTs) and the SameTeam requirement.</summary>
public class HandlerAuthorizationTests : IClassFixture<AppFactory>
{
    private const string Admin = "admin@saasstarter.com";
    private const string Manager = "manager@saasstarter.com";
    private const string Member = "member@saasstarter.com";

    private readonly AppFactory _factory;
    public HandlerAuthorizationTests(AppFactory factory) => _factory = factory;

    private async Task<(int teamId, string userId)> CreateOtherTeamWithUserAsync(string teamName, string email)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Data.ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var team = new Team { Name = teamName };
        db.Teams.Add(team);
        await db.SaveChangesAsync();

        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "Other Person", TeamId = team.Id };
        Assert.True((await users.CreateAsync(user, BrowserExtensions.Password)).Succeeded);
        await users.AddToRoleAsync(user, Roles.Member);
        return (team.Id, user.Id);
    }

    private async Task<string> CreateUserInTeamAsync(string email, int teamId, string role = Roles.Member)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "Temp " + email, TeamId = teamId };
        Assert.True((await users.CreateAsync(user, BrowserExtensions.Password)).Succeeded);
        await users.AddToRoleAsync(user, role);
        return user.Id;
    }

    [Fact]
    public async Task Manager_cannot_view_another_team()
    {
        var (otherTeam, _) = await CreateOtherTeamWithUserAsync("Ops Team A", "ops-a@test.local");
        var manager = await _factory.LoggedInAsync(Manager);

        foreach (var page in new[] { "/Team", "/Team/Invite", "/Team/Reports" })
        {
            var res = await manager.GetAsync($"{page}?teamId={otherTeam}");
            Assert.True(res.IsAccessDenied(), $"Manager reached {page}?teamId={otherTeam}: {(int)res.StatusCode}");
        }

        // Admin can pick any team.
        var admin = await _factory.LoggedInAsync(Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/Team?teamId={otherTeam}")).StatusCode);
    }

    [Fact]
    public async Task Manager_cannot_remove_or_invite_outside_own_team()
    {
        var (otherTeam, otherUser) = await CreateOtherTeamWithUserAsync("Ops Team B", "ops-b@test.local");
        var salesTeam = await _factory.TeamIdAsync("Sales Team");
        var manager = await _factory.LoggedInAsync(Manager);

        // Other team id in the URL.
        var r1 = await manager.PostFormAsync("/Team", $"/Team?handler=Remove&teamId={otherTeam}&userId={otherUser}", new());
        Assert.True(r1.IsAccessDenied());

        // Own team id, but a user from another team: blocked by the SameTeam user check.
        var r2 = await manager.PostFormAsync("/Team", $"/Team?handler=Remove&teamId={salesTeam}&userId={otherUser}", new());
        Assert.True(r2.IsAccessDenied());

        var r3 = await manager.PostFormAsync("/Team/Invite", $"/Team/Invite?teamId={otherTeam}", new() { ["Email"] = "sneaky@test.local" });
        Assert.True(r3.IsAccessDenied());

        Assert.Equal(otherTeam, await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == otherUser).Select(u => u.TeamId).SingleAsync()));
        Assert.False(await _factory.WithDbAsync(db => db.Invitations.AnyAsync(i => i.Email == "sneaky@test.local")));
    }

    [Fact]
    public async Task Manager_can_remove_member_of_own_team()
    {
        var salesTeam = await _factory.TeamIdAsync("Sales Team");
        var tempId = await CreateUserInTeamAsync("removable@test.local", salesTeam);
        var manager = await _factory.LoggedInAsync(Manager);

        var res = await manager.PostFormAsync("/Team", $"/Team?handler=Remove&teamId={salesTeam}&userId={tempId}", new());
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.False(res.IsAccessDenied());
        Assert.Null(await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == tempId).Select(u => u.TeamId).SingleAsync()));
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == AuditActions.TeamMemberRemoved && a.EntityId == tempId)));
    }

    [Fact]
    public async Task Manager_cannot_remove_themselves()
    {
        var salesTeam = await _factory.TeamIdAsync("Sales Team");
        var managerId = await _factory.UserIdAsync(Manager);
        var manager = await _factory.LoggedInAsync(Manager);

        await manager.PostFormAsync("/Team", $"/Team?handler=Remove&teamId={salesTeam}&userId={managerId}", new());
        Assert.Equal(salesTeam, await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == managerId).Select(u => u.TeamId).SingleAsync()));
    }

    [Theory]
    [InlineData(Member)]
    [InlineData(Manager)]
    public async Task Non_admins_cannot_post_to_admin_handlers(string email)
    {
        var memberId = await _factory.UserIdAsync(Member);
        var salesTeam = await _factory.TeamIdAsync("Sales Team");
        var client = await _factory.LoggedInAsync(email);

        var posts = new (string url, Dictionary<string, string> fields)[]
        {
            ($"/Admin/Users/Details/{memberId}?handler=ChangeRole", new() { ["NewRole"] = Roles.Admin }),
            ($"/Admin/Users/Details/{memberId}?handler=ToggleActive", new()),
            ($"/Admin/Users/Details/{memberId}?handler=SendReset", new()),
            ("/Admin/Teams?handler=Create", new() { ["NewTeamName"] = "Hacker Team" }),
            ($"/Admin/Teams/Edit/{salesTeam}?handler=Delete", new()),
            ("/Admin/Settings", new() { ["Input.CompanyName"] = "Pwned", ["Input.DefaultRole"] = Roles.Manager, ["Input.PasswordMinLength"] = "8" }),
        };

        foreach (var (url, fields) in posts)
        {
            // Use a token from a page the user can legitimately open.
            var res = await client.PostFormAsync("/Profile", url, fields);
            Assert.True(res.IsAccessDenied(), $"{email} POST {url} => {(int)res.StatusCode} {res.Headers.Location}");
        }

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var member = await users.FindByIdAsync(memberId);
        Assert.Equal(new[] { Roles.Member }, await users.GetRolesAsync(member!));
        Assert.True(member!.IsActive);
        Assert.False(await _factory.WithDbAsync(db => db.Teams.AnyAsync(t => t.Name == "Hacker Team")));
        Assert.True(await _factory.WithDbAsync(db => db.Teams.AnyAsync(t => t.Id == salesTeam)));
        Assert.NotEqual("Pwned", await _factory.WithDbAsync(db => db.SystemSettings.Where(s => s.Key == SettingKeys.CompanyName).Select(s => s.Value).SingleAsync()));
    }

    [Fact]
    public async Task Member_cannot_post_team_handlers()
    {
        var salesTeam = await _factory.TeamIdAsync("Sales Team");
        var memberId = await _factory.UserIdAsync(Member);
        var client = await _factory.LoggedInAsync(Member);

        var r1 = await client.PostFormAsync("/Profile", $"/Team?handler=Remove&teamId={salesTeam}&userId={memberId}", new());
        var r2 = await client.PostFormAsync("/Profile", $"/Team/Invite?teamId={salesTeam}", new() { ["Email"] = "x@test.local" });
        Assert.True(r1.IsAccessDenied());
        Assert.True(r2.IsAccessDenied());
    }

    [Fact]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var admin = await _factory.LoggedInAsync(Admin);
        var res = await admin.PostAsync("/Admin/Teams?handler=Create",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["NewTeamName"] = "No Token Team" }));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False(await _factory.WithDbAsync(db => db.Teams.AnyAsync(t => t.Name == "No Token Team")));
    }

    [Fact]
    public async Task Users_can_only_mark_their_own_notifications()
    {
        var adminId = await _factory.UserIdAsync(Admin);
        var notificationId = await _factory.WithDbAsync(async db =>
        {
            var n = new Notification { UserId = adminId, Title = "Private", Message = "Admin only" };
            db.Notifications.Add(n);
            await db.SaveChangesAsync();
            return n.Id;
        });

        var member = await _factory.LoggedInAsync(Member);
        var res = await member.PostFormAsync("/Notifications", $"/Notifications?handler=MarkRead&id={notificationId}", new());
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.False(await _factory.WithDbAsync(db => db.Notifications.Where(n => n.Id == notificationId).Select(n => n.IsRead).SingleAsync()));
    }
}

/// <summary>Admin user-management actions.</summary>
public class AdminActionTests : IClassFixture<AppFactory>
{
    private const string Admin = "admin@saasstarter.com";
    private readonly AppFactory _factory;
    public AdminActionTests(AppFactory factory) => _factory = factory;

    private async Task<string> CreateUserAsync(string email, string role = Roles.Member)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "User " + email };
        Assert.True((await users.CreateAsync(user, BrowserExtensions.Password)).Succeeded);
        await users.AddToRoleAsync(user, role);
        return user.Id;
    }

    [Fact]
    public async Task Admin_changes_role_with_audit_and_notification()
    {
        var id = await CreateUserAsync("promote@test.local");
        var admin = await _factory.LoggedInAsync(Admin);

        var res = await admin.PostFormAsync($"/Admin/Users/Details/{id}", $"/Admin/Users/Details/{id}?handler=ChangeRole",
            new() { ["NewRole"] = Roles.Manager });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal(new[] { Roles.Manager }, await users.GetRolesAsync((await users.FindByIdAsync(id))!));
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == AuditActions.RoleChanged && a.EntityId == id)));
        Assert.True(await _factory.WithDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == id && n.Title.Contains("role"))));
        Assert.Contains(_factory.Emails.Sent, e => e.To == "promote@test.local" && e.Subject.Contains("role"));

        // The promoted user can now reach manager pages.
        var promoted = await _factory.LoggedInAsync("promote@test.local");
        Assert.Equal(HttpStatusCode.OK, (await promoted.GetAsync("/Team")).StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_demote_or_deactivate_self()
    {
        var adminId = await _factory.UserIdAsync(Admin);
        var admin = await _factory.LoggedInAsync(Admin);

        await admin.PostFormAsync($"/Admin/Users/Details/{adminId}", $"/Admin/Users/Details/{adminId}?handler=ChangeRole", new() { ["NewRole"] = Roles.Member });
        await admin.PostFormAsync($"/Admin/Users/Details/{adminId}", $"/Admin/Users/Details/{adminId}?handler=ToggleActive", new());

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/Admin/Users")).StatusCode);
        Assert.True(await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == adminId).Select(u => u.IsActive).SingleAsync()));
    }

    [Fact]
    public async Task Deactivated_user_cannot_log_in()
    {
        var id = await CreateUserAsync("deactivate@test.local");
        var admin = await _factory.LoggedInAsync(Admin);
        await admin.PostFormAsync($"/Admin/Users/Details/{id}", $"/Admin/Users/Details/{id}?handler=ToggleActive", new());
        Assert.False(await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == id).Select(u => u.IsActive).SingleAsync()));

        var client = _factory.CreateBrowser();
        var res = await client.LoginAsync("deactivate@test.local");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode); // login page re-rendered with an error
        Assert.Contains("deactivated", await res.Content.ReadAsStringAsync());
        Assert.True((await client.GetAsync("/Dashboard")).IsLoginRedirect());
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == AuditActions.UserDeactivated && a.EntityId == id)));
    }

    [Fact]
    public async Task Admin_users_list_supports_search_and_filters()
    {
        var admin = await _factory.LoggedInAsync(Admin);
        var html = await admin.GetStringAsync("/Admin/Users?Search=manager%40saasstarter&Role=Manager&Status=active");
        Assert.Contains("manager@saasstarter.com", html);
        Assert.DoesNotContain("member@saasstarter.com", html);

        var none = await admin.GetStringAsync("/Admin/Users?Role=Admin&Search=member%40");
        Assert.Contains("No users found", none);
    }

    [Fact]
    public async Task Admin_sends_password_reset()
    {
        var id = await CreateUserAsync("reset-by-admin@test.local");
        var admin = await _factory.LoggedInAsync(Admin);
        await admin.PostFormAsync($"/Admin/Users/Details/{id}", $"/Admin/Users/Details/{id}?handler=SendReset", new());
        Assert.Contains(_factory.Emails.Sent, e => e.To == "reset-by-admin@test.local" && e.Subject.Contains("Reset"));
    }

    [Fact]
    public async Task Admin_team_lifecycle()
    {
        var admin = await _factory.LoggedInAsync(Admin);
        await admin.PostFormAsync("/Admin/Teams", "/Admin/Teams?handler=Create", new() { ["NewTeamName"] = "Lifecycle Team" });
        var teamId = await _factory.TeamIdAsync("Lifecycle Team");

        await admin.PostFormAsync($"/Admin/Teams/Edit/{teamId}", $"/Admin/Teams/Edit/{teamId}?handler=Rename", new() { ["Name"] = "Renamed Team" });
        Assert.Equal("Renamed Team", await _factory.WithDbAsync(db => db.Teams.Where(t => t.Id == teamId).Select(t => t.Name).SingleAsync()));

        var mgrId = await CreateUserAsync("new-manager@test.local", Roles.Manager);
        await admin.PostFormAsync($"/Admin/Teams/Edit/{teamId}", $"/Admin/Teams/Edit/{teamId}?handler=AssignManager", new() { ["ManagerId"] = mgrId });
        Assert.Equal(mgrId, await _factory.WithDbAsync(db => db.Teams.Where(t => t.Id == teamId).Select(t => t.ManagerId).SingleAsync()));
        Assert.Equal(teamId, await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == mgrId).Select(u => u.TeamId).SingleAsync()));

        // Only Managers can be assigned.
        var memberId = await CreateUserAsync("not-a-manager@test.local");
        await admin.PostFormAsync($"/Admin/Teams/Edit/{teamId}", $"/Admin/Teams/Edit/{teamId}?handler=AssignManager", new() { ["ManagerId"] = memberId });
        Assert.Equal(mgrId, await _factory.WithDbAsync(db => db.Teams.Where(t => t.Id == teamId).Select(t => t.ManagerId).SingleAsync()));

        await admin.PostFormAsync($"/Admin/Teams/Edit/{teamId}", $"/Admin/Teams/Edit/{teamId}?handler=Delete", new());
        Assert.False(await _factory.WithDbAsync(db => db.Teams.AnyAsync(t => t.Id == teamId)));
        Assert.Null(await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == mgrId).Select(u => u.TeamId).SingleAsync()));

        foreach (var action in new[] { AuditActions.TeamCreated, AuditActions.TeamRenamed, AuditActions.TeamManagerAssigned, AuditActions.TeamDeleted })
            Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == action && a.EntityId == teamId.ToString())), action);
    }

    [Fact]
    public async Task Settings_reject_admin_as_default_role_and_apply_password_rules()
    {
        var admin = await _factory.LoggedInAsync(Admin);
        var bad = await admin.PostFormAsync("/Admin/Settings", "/Admin/Settings", new()
        {
            ["Input.CompanyName"] = "Acme", ["Input.DefaultRole"] = Roles.Admin, ["Input.PasswordMinLength"] = "8"
        });
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode); // re-rendered with validation error
        Assert.Equal(Roles.Member, await _factory.WithDbAsync(db => db.SystemSettings.Where(s => s.Key == SettingKeys.DefaultRole).Select(s => s.Value).SingleAsync()));

        var tooShort = await admin.PostFormAsync("/Admin/Settings", "/Admin/Settings", new()
        {
            ["Input.CompanyName"] = "Acme", ["Input.DefaultRole"] = Roles.Member, ["Input.PasswordMinLength"] = "4"
        });
        Assert.Equal(HttpStatusCode.OK, tooShort.StatusCode);
        Assert.Equal("8", await _factory.WithDbAsync(db => db.SystemSettings.Where(s => s.Key == SettingKeys.PasswordMinLength).Select(s => s.Value).SingleAsync()));
    }
}
