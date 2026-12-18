using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Dashboard;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly ITeamService _teams;
    private readonly UserManager<ApplicationUser> _users;

    public IndexModel(ApplicationDbContext db, ITeamService teams, UserManager<ApplicationUser> users)
    {
        _db = db;
        _teams = teams;
        _users = users;
    }

    public string Role { get; set; } = Roles.Member;
    public string FullName { get; set; } = "";

    // Admin
    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int NewThisWeek { get; set; }
    public int TeamsCount { get; set; }
    public List<ApplicationUser> RecentSignups { get; set; } = new();

    // Manager
    public Models.Team? Team { get; set; }
    public int TeamSize { get; set; }
    public int PendingInvites { get; set; }

    // Shared
    public List<AuditLog> Activity { get; set; } = new();
    public Dictionary<string, string> UserNames { get; set; } = new();
    public int UnreadNotifications { get; set; }

    public async Task OnGetAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var me = await _users.GetUserAsync(User);
        FullName = me?.FullName ?? "";
        UnreadNotifications = await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);

        if (User.IsInRole(Roles.Admin))
        {
            Role = Roles.Admin;
            var weekAgo = DateTime.UtcNow.AddDays(-7);
            TotalUsers = await _db.Users.CountAsync();
            ActiveUsers = await _db.Users.CountAsync(u => u.IsActive);
            NewThisWeek = await _db.Users.CountAsync(u => u.CreatedAt >= weekAgo);
            TeamsCount = await _db.Teams.CountAsync();
            RecentSignups = await _db.Users.OrderByDescending(u => u.CreatedAt).Take(5).ToListAsync();
            Activity = await _db.AuditLogs.AsNoTracking().RecentAsync(8);
        }
        else if (User.IsInRole(Roles.Manager))
        {
            Role = Roles.Manager;
            Team = await _teams.GetManagedTeamAsync(userId);
            if (Team != null)
            {
                var memberIds = await _db.Users.Where(u => u.TeamId == Team.Id).Select(u => u.Id).ToListAsync();
                TeamSize = memberIds.Count;
                PendingInvites = await _db.Invitations.CountAsync(i =>
                    i.TeamId == Team.Id && i.Status == InvitationStatus.Pending && i.ExpiresAt > DateTime.UtcNow);
                Activity = await _db.AuditLogs.AsNoTracking().ForUsers(memberIds).RecentAsync(10);
            }
        }
        else
        {
            Activity = await _db.AuditLogs.AsNoTracking().Where(a => a.UserId == userId).RecentAsync(8);
            if (me?.TeamId != null)
                Team = await _db.Teams.FindAsync(me.TeamId);
        }

        var ids = Activity.Where(a => a.UserId != null).Select(a => a.UserId!).Distinct().ToList();
        UserNames = await _db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName);
    }
}
