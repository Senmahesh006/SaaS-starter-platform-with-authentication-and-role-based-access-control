using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;

namespace SaasStarter.Services;

public record ServiceResult(bool Succeeded, string? Error = null)
{
    public static ServiceResult Ok() => new(true);
    public static ServiceResult Fail(string error) => new(false, error);
}

public interface ITeamService
{
    /// <summary>The team a Manager manages (Team.ManagerId), or null.</summary>
    Task<Team?> GetManagedTeamAsync(string userId);
    Task<List<ApplicationUser>> GetMembersAsync(int teamId);

    Task<ServiceResult> CreateTeamAsync(string name);
    Task<ServiceResult> RenameTeamAsync(int teamId, string name);
    Task<ServiceResult> DeleteTeamAsync(int teamId);
    Task<ServiceResult> AssignManagerAsync(int teamId, string? managerId);
    Task<ServiceResult> RemoveMemberAsync(int teamId, string userId);

    Task<ServiceResult> InviteAsync(int teamId, string email, ApplicationUser invitedBy, string registerUrlTemplate);
    Task<ServiceResult> RevokeInviteAsync(int teamId, int invitationId);
    Task<Invitation?> FindValidInvitationAsync(string token);
    Task AcceptInvitationAsync(Invitation invitation, ApplicationUser user);

    /// <summary>Clears a team's manager link when the user stops being its manager (role change, deactivation).</summary>
    Task ReleaseManagedTeamAsync(string userId);
}

public class TeamService : ITeamService
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly IEmailSender _email;
    private readonly ISettingsService _settings;

    public TeamService(ApplicationDbContext db, UserManager<ApplicationUser> users, IAuditService audit,
        INotificationService notifications, IEmailSender email, ISettingsService settings)
    {
        _db = db;
        _users = users;
        _audit = audit;
        _notifications = notifications;
        _email = email;
        _settings = settings;
    }

    public Task<Team?> GetManagedTeamAsync(string userId) =>
        _db.Teams.FirstOrDefaultAsync(t => t.ManagerId == userId);

    public Task<List<ApplicationUser>> GetMembersAsync(int teamId) =>
        _db.Users.Where(u => u.TeamId == teamId).OrderBy(u => u.FullName).ToListAsync();

    public async Task<ServiceResult> CreateTeamAsync(string name)
    {
        name = name.Trim();
        if (await _db.Teams.AnyAsync(t => t.Name == name))
            return ServiceResult.Fail($"A team named '{name}' already exists.");

        var team = new Team { Name = name };
        _db.Teams.Add(team);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamCreated, nameof(Team), team.Id.ToString(), $"Created team '{name}'");
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RenameTeamAsync(int teamId, string name)
    {
        name = name.Trim();
        var team = await _db.Teams.FindAsync(teamId);
        if (team == null) return ServiceResult.Fail("Team not found.");
        if (await _db.Teams.AnyAsync(t => t.Name == name && t.Id != teamId))
            return ServiceResult.Fail($"A team named '{name}' already exists.");

        var old = team.Name;
        team.Name = name;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamRenamed, nameof(Team), team.Id.ToString(), $"Renamed '{old}' to '{name}'");
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> DeleteTeamAsync(int teamId)
    {
        var team = await _db.Teams.FindAsync(teamId);
        if (team == null) return ServiceResult.Fail("Team not found.");

        // Detach members explicitly (SQLite and SQL Server both honour SetNull, but this keeps tracked entities consistent).
        var members = await _db.Users.Where(u => u.TeamId == teamId).ToListAsync();
        foreach (var m in members) m.TeamId = null;
        _db.Invitations.RemoveRange(_db.Invitations.Where(i => i.TeamId == teamId));
        team.ManagerId = null;
        await _db.SaveChangesAsync();

        _db.Teams.Remove(team);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamDeleted, nameof(Team), teamId.ToString(),
            $"Deleted team '{team.Name}' ({members.Count} member(s) unassigned)");
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> AssignManagerAsync(int teamId, string? managerId)
    {
        var team = await _db.Teams.FindAsync(teamId);
        if (team == null) return ServiceResult.Fail("Team not found.");

        if (string.IsNullOrEmpty(managerId))
        {
            team.ManagerId = null;
            await _db.SaveChangesAsync();
            await _audit.LogAsync(AuditActions.TeamManagerAssigned, nameof(Team), team.Id.ToString(), $"Removed manager of '{team.Name}'");
            return ServiceResult.Ok();
        }

        var manager = await _users.FindByIdAsync(managerId);
        if (manager == null) return ServiceResult.Fail("User not found.");
        if (!manager.IsActive) return ServiceResult.Fail("Deactivated users cannot manage a team.");
        if (!await _users.IsInRoleAsync(manager, Roles.Manager))
            return ServiceResult.Fail("Only users with the Manager role can be assigned as a team manager.");

        // A manager manages exactly one team, and is a member of it.
        var previous = await _db.Teams.Where(t => t.ManagerId == managerId && t.Id != teamId).ToListAsync();
        foreach (var p in previous) p.ManagerId = null;
        team.ManagerId = manager.Id;
        manager.TeamId = team.Id;
        await _db.SaveChangesAsync();

        await _audit.LogAsync(AuditActions.TeamManagerAssigned, nameof(Team), team.Id.ToString(),
            $"Assigned {manager.Email} as manager of '{team.Name}'");
        await _notifications.NotifyAsync(manager, "You are now a team manager",
            $"You have been assigned as the manager of {team.Name}.", sendEmail: false);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RemoveMemberAsync(int teamId, string userId)
    {
        var team = await _db.Teams.FindAsync(teamId);
        var user = await _users.FindByIdAsync(userId);
        if (team == null || user == null || user.TeamId != teamId)
            return ServiceResult.Fail("That user is not a member of this team.");
        if (team.ManagerId == userId)
            return ServiceResult.Fail("The team's manager cannot be removed. Assign a different manager first.");

        user.TeamId = null;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamMemberRemoved, nameof(ApplicationUser), user.Id,
            $"Removed {user.Email} from '{team.Name}'");
        await _notifications.NotifyAsync(user, "Removed from team", $"You have been removed from {team.Name}.", sendEmail: false);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> InviteAsync(int teamId, string email, ApplicationUser invitedBy, string registerUrlTemplate)
    {
        email = email.Trim();
        var team = await _db.Teams.FindAsync(teamId);
        if (team == null) return ServiceResult.Fail("Team not found.");

        var existingUser = await _users.FindByEmailAsync(email);
        if (existingUser != null)
        {
            if (existingUser.TeamId == teamId)
                return ServiceResult.Fail($"{email} is already a member of {team.Name}.");
            // Existing accounts cannot be pulled between teams via invite; that is an admin action.
            await _notifications.NotifyAsync(existingUser, "Team invitation",
                $"{invitedBy.FullName} tried to invite you to {team.Name}. Ask an administrator to move your account.",
                sendEmail: true);
            await _audit.LogAsync(AuditActions.InviteSent, nameof(Team), team.Id.ToString(),
                $"Invite to existing user {email} for '{team.Name}' (notified only)");
            return ServiceResult.Fail($"{email} already has an account. They have been notified; an administrator can move them to this team.");
        }

        var pending = await _db.Invitations
            .Where(i => i.Email == email && i.TeamId == teamId && i.Status == InvitationStatus.Pending)
            .ToListAsync();
        foreach (var p in pending) p.Status = InvitationStatus.Expired; // superseded by the new invite

        var invitation = new Invitation
        {
            Email = email,
            TeamId = teamId,
            InvitedById = invitedBy.Id,
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.Add(InvitationLifetime),
            Status = InvitationStatus.Pending
        };
        _db.Invitations.Add(invitation);
        await _db.SaveChangesAsync();

        var url = registerUrlTemplate.Replace("__TOKEN__", invitation.Token);
        var settings = await _settings.GetAsync();
        var body = $"<p><strong>{WebUtility.HtmlEncode(invitedBy.FullName)}</strong> has invited you to join " +
                   $"<strong>{WebUtility.HtmlEncode(team.Name)}</strong> on {WebUtility.HtmlEncode(settings.CompanyName)}.</p>" +
                   $"<p>This invitation expires on {invitation.ExpiresAt:dd MMM yyyy} (UTC).</p>";
        await _email.SendEmailAsync(email, $"You're invited to join {team.Name}",
            EmailTemplates.Build(settings.CompanyName, "You've been invited", body, "Accept invitation", url));

        await _audit.LogAsync(AuditActions.InviteSent, nameof(Invitation), invitation.Id.ToString(),
            $"Invited {email} to '{team.Name}'");
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RevokeInviteAsync(int teamId, int invitationId)
    {
        var inv = await _db.Invitations.FirstOrDefaultAsync(i => i.Id == invitationId && i.TeamId == teamId);
        if (inv == null) return ServiceResult.Fail("Invitation not found.");
        if (inv.Status != InvitationStatus.Pending) return ServiceResult.Fail("Only pending invitations can be revoked.");

        inv.Status = InvitationStatus.Expired;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.InviteRevoked, nameof(Invitation), inv.Id.ToString(), $"Revoked invite for {inv.Email}");
        return ServiceResult.Ok();
    }

    public async Task<Invitation?> FindValidInvitationAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var inv = await _db.Invitations.Include(i => i.Team).FirstOrDefaultAsync(i => i.Token == token);
        if (inv == null || inv.Status != InvitationStatus.Pending) return null;
        if (inv.ExpiresAt <= DateTime.UtcNow)
        {
            inv.Status = InvitationStatus.Expired;
            await _db.SaveChangesAsync();
            return null;
        }
        return inv;
    }

    public async Task AcceptInvitationAsync(Invitation invitation, ApplicationUser user)
    {
        var inv = await _db.Invitations.Include(i => i.Team).FirstAsync(i => i.Id == invitation.Id);
        inv.Status = InvitationStatus.Accepted;
        await _db.SaveChangesAsync();

        await _audit.LogAsync(AuditActions.InviteAccepted, nameof(Invitation), inv.Id.ToString(),
            $"{user.Email} accepted invite to '{inv.Team?.Name}'", user.Id);
        await _audit.LogAsync(AuditActions.TeamMemberJoined, nameof(Team), inv.TeamId.ToString(),
            $"{user.Email} joined '{inv.Team?.Name}'", user.Id);

        if (inv.InvitedById != null && await _users.FindByIdAsync(inv.InvitedById) is { } inviter)
            await _notifications.NotifyAsync(inviter, "Invitation accepted",
                $"{user.FullName} ({user.Email}) accepted your invitation and joined {inv.Team?.Name}.", sendEmail: false);
    }

    public async Task ReleaseManagedTeamAsync(string userId)
    {
        var teams = await _db.Teams.Where(t => t.ManagerId == userId).ToListAsync();
        if (teams.Count == 0) return;
        foreach (var t in teams) t.ManagerId = null;
        await _db.SaveChangesAsync();
        foreach (var t in teams)
            await _audit.LogAsync(AuditActions.TeamManagerAssigned, nameof(Team), t.Id.ToString(), $"Manager released from '{t.Name}'");
    }
}
