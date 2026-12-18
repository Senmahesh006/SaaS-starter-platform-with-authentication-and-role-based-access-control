using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Helpers;
using SaasStarter.Models;

namespace SaasStarter.Pages.Admin;

public class AuditLogModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public AuditLogModel(ApplicationDbContext db) => _db = db;

    [BindProperty(SupportsGet = true)] public string? UserId { get; set; }
    [BindProperty(SupportsGet = true)] public string? EventType { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }

    public PagedList<AuditLog> Entries { get; set; } = null!;
    public List<(string Id, string Label)> UserOptions { get; set; } = new();
    public Dictionary<string, string> UserLabels { get; set; } = new();

    public async Task OnGetAsync(int p = 1)
    {
        var users = await _db.Users.AsNoTracking().OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email }).ToListAsync();
        UserOptions = users.Select(u => (u.Id, $"{u.FullName} ({u.Email})")).ToList();
        UserLabels = users.ToDictionary(u => u.Id, u => u.FullName);

        if (From.HasValue && To.HasValue && From > To)
        {
            ModelState.AddModelError(string.Empty, "'From' must be on or before 'To'.");
            (From, To) = (To, From);
        }

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(UserId)) query = query.Where(a => a.UserId == UserId);
        if (!string.IsNullOrEmpty(EventType)) query = query.Where(a => a.Action == EventType);
        if (From.HasValue) query = query.Where(a => a.Timestamp >= From.Value.Date);
        if (To.HasValue) query = query.Where(a => a.Timestamp < To.Value.Date.AddDays(1));

        Entries = await PagedList<AuditLog>.CreateAsync(query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id), p, 25);
    }
}
