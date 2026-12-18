using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Helpers;
using SaasStarter.Models;

namespace SaasStarter.Pages.Activity;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public IndexModel(ApplicationDbContext db) => _db = db;

    public PagedList<AuditLog> Entries { get; set; } = null!;
    public List<string> AvailableActions { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? EventType { get; set; }

    public async Task OnGetAsync(int p = 1)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var query = _db.AuditLogs.AsNoTracking().Where(a => a.UserId == userId);
        AvailableActions = await query.Select(a => a.Action).Distinct().OrderBy(a => a).ToListAsync();
        if (!string.IsNullOrEmpty(EventType)) query = query.Where(a => a.Action == EventType);
        Entries = await PagedList<AuditLog>.CreateAsync(query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id), p, 20);
    }
}
