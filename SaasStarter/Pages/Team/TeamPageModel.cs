using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Team;

/// <summary>
/// Base for the /Team pages (folder already requires ManagerOrAdmin). Resolves which team the request is about
/// and enforces the SameTeam policy on it: Managers are pinned to the team they manage; Admins may pick any team.
/// </summary>
public abstract class TeamPageModel : PageModel
{
    protected readonly ApplicationDbContext Db;
    protected readonly ITeamService Teams;
    protected readonly IAuthorizationService Authorization;

    protected TeamPageModel(ApplicationDbContext db, ITeamService teams, IAuthorizationService authorization)
    {
        Db = db;
        Teams = teams;
        Authorization = authorization;
    }

    public Models.Team? CurrentTeam { get; set; }
    public List<Models.Team> AllTeams { get; set; } = new();
    public bool IsAdmin => User.IsInRole(Roles.Admin);
    protected string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>Returns a Forbid result if the user may not access the requested team; otherwise null.</summary>
    protected async Task<IActionResult?> ResolveTeamAsync(int? teamId)
    {
        if (IsAdmin)
        {
            AllTeams = await Db.Teams.OrderBy(t => t.Name).ToListAsync();
            CurrentTeam = teamId.HasValue ? AllTeams.FirstOrDefault(t => t.Id == teamId) : AllTeams.FirstOrDefault();
            if (teamId.HasValue && CurrentTeam == null) return NotFound();
        }
        else if (teamId.HasValue)
        {
            CurrentTeam = await Db.Teams.FindAsync(teamId.Value);
            if (CurrentTeam == null) return NotFound();
        }
        else
        {
            CurrentTeam = await Teams.GetManagedTeamAsync(CurrentUserId);
        }

        if (CurrentTeam != null)
        {
            var result = await Authorization.AuthorizeAsync(User, CurrentTeam, Policies.SameTeam);
            if (!result.Succeeded) return Forbid();
        }
        return null;
    }

    /// <summary>Loads the target user and checks SameTeam against it.</summary>
    protected async Task<(ApplicationUser? user, IActionResult? denied)> AuthorizeUserAsync(string userId)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null) return (null, NotFound());
        var result = await Authorization.AuthorizeAsync(User, user, Policies.SameTeam);
        return result.Succeeded ? (user, null) : (null, Forbid());
    }
}
