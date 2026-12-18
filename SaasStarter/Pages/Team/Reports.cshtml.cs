using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Team;

public class ReportsModel : TeamPageModel
{
    public ReportsModel(ApplicationDbContext db, ITeamService teams, IAuthorizationService authorization)
        : base(db, teams, authorization) { }

    public int MemberCount { get; set; }
    public int ActiveMembers { get; set; }
    public int InvitesSent { get; set; }
    public int InvitesAccepted { get; set; }
    public int InvitesPending { get; set; }
    public int AcceptanceRate => InvitesSent == 0 ? 0 : (int)Math.Round(100.0 * InvitesAccepted / InvitesSent);
    public List<(string Action, int Count)> ActionCounts { get; set; } = new();
    public List<AuditLog> RecentActivity { get; set; } = new();
    public Dictionary<string, string> UserNames { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int? teamId)
    {
        var denied = await ResolveTeamAsync(teamId);
        if (denied != null) return denied;
        if (CurrentTeam == null) return Page();

        var members = await Db.Users.Where(u => u.TeamId == CurrentTeam.Id)
            .Select(u => new { u.Id, u.FullName, u.IsActive }).ToListAsync();
        MemberCount = members.Count;
        ActiveMembers = members.Count(m => m.IsActive);
        UserNames = members.ToDictionary(m => m.Id, m => m.FullName);

        var invites = await Db.Invitations.Where(i => i.TeamId == CurrentTeam.Id).ToListAsync();
        InvitesSent = invites.Count;
        InvitesAccepted = invites.Count(i => i.Status == InvitationStatus.Accepted);
        InvitesPending = invites.Count(i => i.EffectiveStatus == InvitationStatus.Pending);

        var ids = members.Select(m => m.Id).ToList();
        var since = DateTime.UtcNow.AddDays(-30);
        ActionCounts = (await Db.AuditLogs.ForUsers(ids).Where(a => a.Timestamp >= since)
                .GroupBy(a => a.Action).Select(g => new { g.Key, Count = g.Count() }).ToListAsync())
            .OrderByDescending(x => x.Count).Select(x => (x.Key, x.Count)).ToList();
        RecentActivity = await Db.AuditLogs.AsNoTracking().ForUsers(ids).RecentAsync(15);
        return Page();
    }
}
