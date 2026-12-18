using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Helpers;
using SaasStarter.Models;

namespace SaasStarter.Pages.Admin.Users;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public IndexModel(ApplicationDbContext db) => _db = db;

    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? Role { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }

    public PagedList<ApplicationUser> Users { get; set; } = null!;
    public Dictionary<string, string> UserRoles { get; set; } = new();
    public Dictionary<int, string> TeamNames { get; set; } = new();

    public async Task OnGetAsync(int p = 1)
    {
        IQueryable<ApplicationUser> query = _db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(Search))
        {
            var term = Search.Trim();
            query = query.Where(u => u.FullName.Contains(term) || u.Email!.Contains(term));
        }

        if (!string.IsNullOrEmpty(Role) && Roles.All.Contains(Role))
        {
            var roleId = await _db.Roles.Where(r => r.Name == Role).Select(r => r.Id).FirstOrDefaultAsync();
            query = query.Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));
        }

        query = Status switch
        {
            "active" => query.Where(u => u.IsActive),
            "inactive" => query.Where(u => !u.IsActive),
            _ => query
        };

        Users = await PagedList<ApplicationUser>.CreateAsync(query.OrderBy(u => u.FullName).ThenBy(u => u.Email), p, 10);

        var ids = Users.Items.Select(u => u.Id).ToList();
        UserRoles = await (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           where ids.Contains(ur.UserId)
                           select new { ur.UserId, r.Name })
            .ToDictionaryAsync(x => x.UserId, x => x.Name!);
        TeamNames = await _db.Teams.ToDictionaryAsync(t => t.Id, t => t.Name);
    }
}
