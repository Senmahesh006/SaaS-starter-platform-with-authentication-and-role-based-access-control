using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Team;

public class IndexModel : TeamPageModel
{
    private readonly Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> _users;

    public IndexModel(ApplicationDbContext db, ITeamService teams, IAuthorizationService authorization,
        Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> users) : base(db, teams, authorization)
    {
        _users = users;
    }

    public record MemberRow(ApplicationUser User, string Role, bool IsManager);
    public List<MemberRow> Members { get; set; } = new();
    public string? ManagerName { get; set; }

    public async Task<IActionResult> OnGetAsync(int? teamId)
    {
        var denied = await ResolveTeamAsync(teamId);
        if (denied != null) return denied;
        if (CurrentTeam == null) return Page();

        var members = await Teams.GetMembersAsync(CurrentTeam.Id);
        foreach (var m in members)
        {
            var role = (await _users.GetRolesAsync(m)).FirstOrDefault() ?? Roles.Member;
            Members.Add(new MemberRow(m, role, m.Id == CurrentTeam.ManagerId));
        }
        Members = Members.OrderByDescending(m => m.IsManager).ThenBy(m => m.User.FullName).ToList();
        ManagerName = CurrentTeam.ManagerId == null ? null
            : await Db.Users.Where(u => u.Id == CurrentTeam.ManagerId).Select(u => u.FullName).FirstOrDefaultAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveAsync(int teamId, string userId)
    {
        var denied = await ResolveTeamAsync(teamId);
        if (denied != null) return denied;
        if (CurrentTeam == null) return NotFound();

        var (user, userDenied) = await AuthorizeUserAsync(userId);
        if (userDenied != null) return userDenied;

        var result = await Teams.RemoveMemberAsync(CurrentTeam.Id, user!.Id);
        TempData[result.Succeeded ? "StatusMessage" : "ErrorMessage"] =
            result.Succeeded ? $"{user.FullName} was removed from {CurrentTeam.Name}." : result.Error;
        return RedirectToPage(new { teamId = CurrentTeam.Id });
    }
}
