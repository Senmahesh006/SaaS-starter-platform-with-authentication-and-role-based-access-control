using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Team;

public class InviteModel : TeamPageModel
{
    private readonly UserManager<ApplicationUser> _users;

    public InviteModel(ApplicationDbContext db, ITeamService teams, IAuthorizationService authorization,
        UserManager<ApplicationUser> users) : base(db, teams, authorization)
    {
        _users = users;
    }

    [BindProperty, Required, EmailAddress, StringLength(256), Display(Name = "Email address")]
    public string Email { get; set; } = "";

    public List<Invitation> Invitations { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int? teamId)
    {
        var denied = await ResolveTeamAsync(teamId);
        if (denied != null) return denied;
        await LoadInvitesAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int teamId)
    {
        var denied = await ResolveTeamAsync(teamId);
        if (denied != null) return denied;
        if (CurrentTeam == null) return NotFound();

        if (!ModelState.IsValid)
        {
            await LoadInvitesAsync();
            return Page();
        }

        var me = await _users.GetUserAsync(User);
        var template = Url.Page("/Account/Register", null, new { area = "Identity", invite = "__TOKEN__" }, Request.Scheme)!;
        var result = await Teams.InviteAsync(CurrentTeam.Id, Email, me!, template);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(Email), result.Error!);
            await LoadInvitesAsync();
            return Page();
        }

        TempData["StatusMessage"] = $"Invitation sent to {Email}.";
        return RedirectToPage(new { teamId = CurrentTeam.Id });
    }

    public async Task<IActionResult> OnPostRevokeAsync(int teamId, int id)
    {
        var denied = await ResolveTeamAsync(teamId);
        if (denied != null) return denied;
        if (CurrentTeam == null) return NotFound();

        var result = await Teams.RevokeInviteAsync(CurrentTeam.Id, id);
        TempData[result.Succeeded ? "StatusMessage" : "ErrorMessage"] = result.Succeeded ? "Invitation revoked." : result.Error;
        return RedirectToPage(new { teamId = CurrentTeam.Id });
    }

    private async Task LoadInvitesAsync()
    {
        if (CurrentTeam == null) return;
        Invitations = await Db.Invitations.Include(i => i.InvitedBy)
            .Where(i => i.TeamId == CurrentTeam.Id)
            .OrderByDescending(i => i.CreatedAt).Take(50).ToListAsync();
    }
}
