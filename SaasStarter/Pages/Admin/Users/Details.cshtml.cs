using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Admin.Users;

public class DetailsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly ITeamService _teams;
    private readonly IAccountEmails _accountEmails;

    public DetailsModel(ApplicationDbContext db, UserManager<ApplicationUser> users, IAuditService audit,
        INotificationService notifications, ITeamService teams, IAccountEmails accountEmails)
    {
        _db = db;
        _users = users;
        _audit = audit;
        _notifications = notifications;
        _teams = teams;
        _accountEmails = accountEmails;
    }

    public ApplicationUser TargetUser { get; set; } = null!;
    public string CurrentRole { get; set; } = Roles.Member;
    public string? TeamName { get; set; }
    public bool IsManagerOfTeam { get; set; }
    public bool IsSelf { get; set; }
    public bool IsLockedOut { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public List<Models.Team> AllTeams { get; set; } = new();
    public List<AuditLog> RecentActivity { get; set; } = new();

    [BindProperty, Required] public string NewRole { get; set; } = "";
    [BindProperty] public int? NewTeamId { get; set; }

    public async Task<IActionResult> OnGetAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        NewRole = CurrentRole;
        NewTeamId = TargetUser.TeamId;
        return Page();
    }

    public async Task<IActionResult> OnPostChangeRoleAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!Roles.All.Contains(NewRole))
            return Fail("Choose a valid role.");
        if (IsSelf)
            return Fail("You can't change your own role.");
        if (NewRole == CurrentRole)
            return Fail($"{TargetUser.FullName} already has the {NewRole} role.");

        // Every user has exactly one role.
        var existing = await _users.GetRolesAsync(TargetUser);
        await _users.RemoveFromRolesAsync(TargetUser, existing);
        await _users.AddToRoleAsync(TargetUser, NewRole);

        if (CurrentRole == Roles.Manager)
            await _teams.ReleaseManagedTeamAsync(TargetUser.Id);

        await _audit.LogAsync(AuditActions.RoleChanged, nameof(ApplicationUser), TargetUser.Id,
            $"{TargetUser.Email}: {CurrentRole} → {NewRole}");
        await _notifications.NotifyAsync(TargetUser, "Your role has changed",
            $"An administrator changed your role from {CurrentRole} to {NewRole}.");

        TempData["StatusMessage"] = $"{TargetUser.FullName} is now a {NewRole}. The change applies to their session within a minute.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostToggleActiveAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (IsSelf) return Fail("You can't deactivate your own account.");

        TargetUser.IsActive = !TargetUser.IsActive;
        await _users.UpdateAsync(TargetUser);

        if (!TargetUser.IsActive)
        {
            // Invalidate existing sessions (checked every minute by the security stamp validator).
            await _users.UpdateSecurityStampAsync(TargetUser);
            await _teams.ReleaseManagedTeamAsync(TargetUser.Id);
            await _audit.LogAsync(AuditActions.UserDeactivated, nameof(ApplicationUser), TargetUser.Id, TargetUser.Email);
            TempData["StatusMessage"] = $"{TargetUser.FullName} has been deactivated and signed out.";
        }
        else
        {
            await _audit.LogAsync(AuditActions.UserActivated, nameof(ApplicationUser), TargetUser.Id, TargetUser.Email);
            TempData["StatusMessage"] = $"{TargetUser.FullName} has been activated.";
        }
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostSendResetAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!TargetUser.IsActive) return Fail("Activate the account before sending a password reset.");

        await _accountEmails.SendPasswordResetAsync(TargetUser);
        await _audit.LogAsync(AuditActions.PasswordResetSent, nameof(ApplicationUser), TargetUser.Id,
            $"Reset link sent to {TargetUser.Email} by an administrator");
        TempData["StatusMessage"] = $"A password reset link was sent to {TargetUser.Email}. It expires in 1 hour.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostChangeTeamAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (NewTeamId == TargetUser.TeamId) return Fail("The user is already in that team.");

        Models.Team? newTeam = null;
        if (NewTeamId.HasValue)
        {
            newTeam = await _db.Teams.FindAsync(NewTeamId.Value);
            if (newTeam == null) return Fail("Team not found.");
        }

        var oldTeamName = TeamName ?? "no team";
        await _teams.ReleaseManagedTeamAsync(TargetUser.Id);
        TargetUser.TeamId = newTeam?.Id;
        await _users.UpdateAsync(TargetUser);

        await _audit.LogAsync(newTeam == null ? AuditActions.TeamMemberRemoved : AuditActions.TeamMemberJoined,
            nameof(ApplicationUser), TargetUser.Id, $"{TargetUser.Email}: {oldTeamName} → {newTeam?.Name ?? "no team"}");
        await _notifications.NotifyAsync(TargetUser, "Team changed",
            newTeam == null ? "You have been removed from your team." : $"You have been moved to {newTeam.Name}.", sendEmail: false);

        TempData["StatusMessage"] = $"{TargetUser.FullName} moved to {newTeam?.Name ?? "no team"}.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostUnlockAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        await _users.SetLockoutEndDateAsync(TargetUser, null);
        await _users.ResetAccessFailedCountAsync(TargetUser);
        await _audit.LogAsync(AuditActions.UserUnlocked, nameof(ApplicationUser), TargetUser.Id, $"Unlocked {TargetUser.Email}");
        TempData["StatusMessage"] = $"{TargetUser.FullName} has been unlocked.";
        return RedirectToPage(new { id });
    }

    private IActionResult Fail(string message)
    {
        TempData["ErrorMessage"] = message;
        return RedirectToPage(new { id = TargetUser.Id });
    }

    private async Task<bool> LoadAsync(string id)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return false;

        TargetUser = user;
        CurrentRole = (await _users.GetRolesAsync(user)).FirstOrDefault() ?? Roles.Member;
        IsSelf = user.Id == User.FindFirstValue(ClaimTypes.NameIdentifier);
        IsLockedOut = await _users.IsLockedOutAsync(user);
        TwoFactorEnabled = await _users.GetTwoFactorEnabledAsync(user);
        AllTeams = await _db.Teams.OrderBy(t => t.Name).ToListAsync();
        TeamName = AllTeams.FirstOrDefault(t => t.Id == user.TeamId)?.Name;
        IsManagerOfTeam = AllTeams.Any(t => t.ManagerId == user.Id);
        RecentActivity = await _db.AuditLogs.AsNoTracking().Where(a => a.UserId == user.Id).RecentAsync(10);
        return true;
    }
}
