using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Helpers;
using SaasStarter.Models;

namespace SaasStarter.Pages.Notifications;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public IndexModel(ApplicationDbContext db) => _db = db;

    public PagedList<Notification> Items { get; set; } = null!;
    [BindProperty(SupportsGet = true)] public bool UnreadOnly { get; set; }
    public int UnreadCount { get; set; }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task OnGetAsync(int p = 1)
    {
        var query = _db.Notifications.Where(n => n.UserId == UserId);
        UnreadCount = await query.CountAsync(n => !n.IsRead);
        if (UnreadOnly) query = query.Where(n => !n.IsRead);
        Items = await PagedList<Notification>.CreateAsync(
            query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id), p, 15);
    }

    public async Task<IActionResult> OnPostMarkReadAsync(int id)
    {
        // Scoped to the current user: you can only mark your own notifications.
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (n == null) return NotFound();
        n.IsRead = true;
        await _db.SaveChangesAsync();
        return RedirectToPage(new { UnreadOnly });
    }

    public async Task<IActionResult> OnPostMarkAllReadAsync()
    {
        await _db.Notifications.Where(n => n.UserId == UserId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        TempData["StatusMessage"] = "All notifications marked as read.";
        return RedirectToPage();
    }
}
