using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Services;

namespace SaasStarter.Pages.Admin.Teams;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly ITeamService _teams;

    public IndexModel(ApplicationDbContext db, ITeamService teams)
    {
        _db = db;
        _teams = teams;
    }

    public record TeamRow(int Id, string Name, string? ManagerName, string? ManagerEmail, int MemberCount, int PendingInvites, DateTime CreatedAt);
    public List<TeamRow> Teams { get; set; } = new();

    [BindProperty, Required, StringLength(100, MinimumLength = 2), Display(Name = "Team name")]
    public string NewTeamName { get; set; } = "";

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync();
            return Page();
        }
        var result = await _teams.CreateTeamAsync(NewTeamName);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(NewTeamName), result.Error!);
            await LoadAsync();
            return Page();
        }
        TempData["StatusMessage"] = $"Team '{NewTeamName.Trim()}' created.";
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        var now = DateTime.UtcNow;
        Teams = await _db.Teams.AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new TeamRow(
                t.Id, t.Name,
                t.Manager != null ? t.Manager.FullName : null,
                t.Manager != null ? t.Manager.Email : null,
                t.Members.Count,
                _db.Invitations.Count(i => i.TeamId == t.Id && i.Status == Models.InvitationStatus.Pending && i.ExpiresAt > now),
                t.CreatedAt))
            .ToListAsync();
    }
}
