using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;

namespace SaasStarter.Pages.Admin;

/// <summary>Placeholder: no payment provider is wired up.</summary>
public class BillingModel : PageModel
{
    public const string PlanName = "Starter";
    public const int SeatLimit = 25;

    private readonly ApplicationDbContext _db;
    public BillingModel(ApplicationDbContext db) => _db = db;

    public int SeatsUsed { get; set; }
    public int UsagePercent => Math.Min(100, (int)Math.Round(100.0 * SeatsUsed / SeatLimit));

    public async Task OnGetAsync() => SeatsUsed = await _db.Users.CountAsync(u => u.IsActive);
}
