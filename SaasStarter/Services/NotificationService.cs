using System.Net;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;

namespace SaasStarter.Services;

public interface INotificationService
{
    /// <summary>Creates an in-app notification and (optionally) emails the same message.</summary>
    Task NotifyAsync(ApplicationUser user, string title, string message, bool sendEmail = true,
        string? linkText = null, string? linkUrl = null);
    Task<int> GetUnreadCountAsync(string userId);
}

public class NotificationService : INotificationService
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailSender _email;
    private readonly ISettingsService _settings;

    public NotificationService(ApplicationDbContext db, IEmailSender email, ISettingsService settings)
    {
        _db = db;
        _email = email;
        _settings = settings;
    }

    public async Task NotifyAsync(ApplicationUser user, string title, string message, bool sendEmail = true,
        string? linkText = null, string? linkUrl = null)
    {
        _db.Notifications.Add(new Notification
        {
            UserId = user.Id,
            Title = title,
            Message = message,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        if (sendEmail && !string.IsNullOrEmpty(user.Email))
        {
            var settings = await _settings.GetAsync();
            var body = $"<p>Hi {WebUtility.HtmlEncode(user.FullName)},</p><p>{WebUtility.HtmlEncode(message)}</p>";
            await _email.SendEmailAsync(user.Email, $"{settings.CompanyName}: {title}",
                EmailTemplates.Build(settings.CompanyName, title, body, linkText, linkUrl));
        }
    }

    public Task<int> GetUnreadCountAsync(string userId) =>
        _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
}
