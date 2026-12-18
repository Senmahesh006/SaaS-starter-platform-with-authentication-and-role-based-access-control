using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Data;
using SaasStarter.Helpers;
using SaasStarter.Models;

namespace SaasStarter.Pages.Profile;

public class LoginHistoryModel : PageModel
{
    private static readonly string[] LoginActions =
        { AuditActions.Login, AuditActions.LoginFailed, AuditActions.Lockout, AuditActions.Logout };

    private readonly ApplicationDbContext _db;
    public LoginHistoryModel(ApplicationDbContext db) => _db = db;

    public PagedList<AuditLog> Entries { get; set; } = null!;

    public async Task OnGetAsync(int p = 1)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var query = _db.AuditLogs
            .Where(a => a.UserId == userId && LoginActions.Contains(a.Action))
            .OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id);
        Entries = await PagedList<AuditLog>.CreateAsync(query, p, 20);
    }
}
