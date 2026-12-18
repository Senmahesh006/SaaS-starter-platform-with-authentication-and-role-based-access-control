using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Admin.Teams;

public class EditModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly ITeamService _teams;
    private readonly UserManager<ApplicationUser> _users;

    public EditModel(ApplicationDbContext db, ITeamService teams, UserManager<ApplicationUser> users)
    {
        _db = db;
        _teams = teams;
        _users = users;
    }

    public Models.Team Team { get; set; } = null!;
    public List<ApplicationUser> Managers { get; set; } = new();
    public int MemberCount { get; set; }

    [BindProperty, Required, StringLength(100, MinimumLength = 2), Display(Name = "Team name")]
    public string Name { get; set; } = "";

    [BindProperty, Display(Name = "Manager")]
    public string? ManagerId { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        Name = Team.Name;
        ManagerId = Team.ManagerId;
        return Page();
    }

    public async Task<IActionResult> OnPostRenameAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        ModelState.Remove(nameof(ManagerId));
        if (!ModelState.IsValid) return Page();

        var result = await _teams.RenameTeamAsync(id, Name);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(Name), result.Error!);
            return Page();
        }
        TempData["StatusMessage"] = "Team renamed.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAssignManagerAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        var result = await _teams.AssignManagerAsync(id, ManagerId);
        TempData[result.Succeeded ? "StatusMessage" : "ErrorMessage"] =
            result.Succeeded ? (string.IsNullOrEmpty(ManagerId) ? "Manager removed." : "Manager assigned.") : result.Error;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        var result = await _teams.DeleteTeamAsync(id);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.Error;
            return RedirectToPage(new { id });
        }
        TempData["StatusMessage"] = $"Team '{Team.Name}' deleted. Its members are now unassigned.";
        return RedirectToPage("./Index");
    }

    private async Task<bool> LoadAsync(int id)
    {
        var team = await _db.Teams.FirstOrDefaultAsync(t => t.Id == id);
        if (team == null) return false;
        Team = team;
        MemberCount = await _db.Users.CountAsync(u => u.TeamId == id);
        Managers = (await _users.GetUsersInRoleAsync(Roles.Manager)).Where(u => u.IsActive).OrderBy(u => u.FullName).ToList();
        return true;
    }
}
