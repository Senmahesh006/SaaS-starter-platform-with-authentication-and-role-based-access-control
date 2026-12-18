using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;

namespace SaasStarter.ViewComponents;

public class NotificationBellViewModel
{
    public int UnreadCount { get; set; }
    public List<Notification> Latest { get; set; } = new();
}

public class NotificationBellViewComponent : ViewComponent
{
    private readonly ApplicationDbContext _db;
    public NotificationBellViewComponent(ApplicationDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        var model = new NotificationBellViewModel();
        if (userId != null)
        {
            model.UnreadCount = await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
            model.Latest = await _db.Notifications.Where(n => n.UserId == userId)
                .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(5).ToListAsync();
        }
        return View(model);
    }
}
