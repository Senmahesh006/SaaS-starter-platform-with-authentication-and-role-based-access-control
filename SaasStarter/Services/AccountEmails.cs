using System.Net;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using SaasStarter.Models;

namespace SaasStarter.Services;

public interface IAccountEmails
{
    Task SendEmailConfirmationAsync(ApplicationUser user);
    Task SendPasswordResetAsync(ApplicationUser user);
}

/// <summary>Builds confirmation / reset links and sends them. Used by the Identity pages and by admins.</summary>
public class AccountEmails : IAccountEmails
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IEmailSender _email;
    private readonly ISettingsService _settings;
    private readonly LinkGenerator _links;
    private readonly IHttpContextAccessor _http;

    public AccountEmails(UserManager<ApplicationUser> users, IEmailSender email, ISettingsService settings,
        LinkGenerator links, IHttpContextAccessor http)
    {
        _users = users;
        _email = email;
        _settings = settings;
        _links = links;
        _http = http;
    }

    public async Task SendEmailConfirmationAsync(ApplicationUser user)
    {
        var token = await _users.GenerateEmailConfirmationTokenAsync(user);
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var url = PageUrl("/Account/ConfirmEmail", new { area = "Identity", userId = user.Id, code });

        var s = await _settings.GetAsync();
        var body = $"<p>Hi {WebUtility.HtmlEncode(user.FullName)},</p>" +
                   $"<p>Thanks for signing up for {WebUtility.HtmlEncode(s.CompanyName)}. Please confirm your email address to activate your account.</p>";
        await _email.SendEmailAsync(user.Email!, "Confirm your email",
            EmailTemplates.Build(s.CompanyName, "Confirm your email", body, "Confirm email", url));
    }

    public async Task SendPasswordResetAsync(ApplicationUser user)
    {
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var url = PageUrl("/Account/ResetPassword", new { area = "Identity", code, email = user.Email });

        var s = await _settings.GetAsync();
        var body = $"<p>Hi {WebUtility.HtmlEncode(user.FullName)},</p>" +
                   "<p>We received a request to reset your password. This link is valid for <strong>1 hour</strong>. " +
                   "If you didn't request this, you can safely ignore this email.</p>";
        await _email.SendEmailAsync(user.Email!, "Reset your password",
            EmailTemplates.Build(s.CompanyName, "Reset your password", body, "Reset password", url));
    }

    private string PageUrl(string page, object values)
    {
        var ctx = _http.HttpContext ?? throw new InvalidOperationException("No active HTTP request.");
        return _links.GetUriByPage(ctx, page, handler: null, values)
               ?? throw new InvalidOperationException($"Could not build a URL for {page}.");
    }
}

public interface ILoginEvents
{
    Task SignedInAsync(ApplicationUser user, string method);
}

/// <summary>Records a successful sign-in (audit + "new login" notification).</summary>
public class LoginEvents : ILoginEvents
{
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly IHttpContextAccessor _http;

    public LoginEvents(IAuditService audit, INotificationService notifications, IHttpContextAccessor http)
    {
        _audit = audit;
        _notifications = notifications;
        _http = http;
    }

    public async Task SignedInAsync(ApplicationUser user, string method)
    {
        var ctx = _http.HttpContext;
        var ip = ClientInfo.GetIpAddress(ctx) ?? "unknown";
        var device = ClientInfo.GetUserAgent(ctx);

        await _audit.LogAsync(AuditActions.Login, nameof(ApplicationUser), user.Id, $"{method} · {device}", user.Id);
        await _notifications.NotifyAsync(user, "New sign-in to your account",
            $"Your account was signed in at {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC from IP {ip} ({device}). " +
            "If this wasn't you, change your password immediately.");
    }
}
