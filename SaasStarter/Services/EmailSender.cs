using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace SaasStarter.Services;

public interface IEmailSender
{
    Task SendEmailAsync(string toEmail, string subject, string htmlBody);
}

public class EmailSettings
{
    /// <summary>Pickup (write .html files to disk, for development), Smtp, or SendGrid.</summary>
    public string Provider { get; set; } = "Pickup";
    public string FromAddress { get; set; } = "no-reply@saasstarter.local";
    public string FromName { get; set; } = "SaasStarter";
    public string PickupDirectory { get; set; } = "App_Data/emails";
    public SmtpSettings Smtp { get; set; } = new();
    public SendGridSettings SendGrid { get; set; } = new();

    public class SmtpSettings
    {
        public string Host { get; set; } = "";
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string? Username { get; set; }
        public string? Password { get; set; }
    }

    public class SendGridSettings
    {
        public string? ApiKey { get; set; }
    }
}

/// <summary>
/// Sends email through the provider configured in "Email:Provider".
/// Failures are logged rather than thrown so that a mail outage never breaks a user flow.
/// </summary>
public class EmailSender : IEmailSender
{
    private readonly EmailSettings _settings;
    private readonly ILogger<EmailSender> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _env;

    public EmailSender(IOptions<EmailSettings> settings, ILogger<EmailSender> logger,
        IHttpClientFactory httpClientFactory, IWebHostEnvironment env)
    {
        _settings = settings.Value;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _env = env;
    }

    public async Task SendEmailAsync(string toEmail, string subject, string htmlBody)
    {
        try
        {
            switch (_settings.Provider.ToLowerInvariant())
            {
                case "smtp":
                    await SendSmtpAsync(toEmail, subject, htmlBody);
                    break;
                case "sendgrid":
                    await SendSendGridAsync(toEmail, subject, htmlBody);
                    break;
                default:
                    await WritePickupAsync(toEmail, subject, htmlBody);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email '{Subject}' to {To} via {Provider}.", subject, toEmail, _settings.Provider);
        }
    }

    private async Task SendSmtpAsync(string to, string subject, string html)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(_settings.FromAddress, _settings.FromName),
            Subject = subject,
            Body = html,
            IsBodyHtml = true
        };
        message.To.Add(to);

        using var client = new SmtpClient(_settings.Smtp.Host, _settings.Smtp.Port)
        {
            EnableSsl = _settings.Smtp.EnableSsl
        };
        if (!string.IsNullOrEmpty(_settings.Smtp.Username))
            client.Credentials = new NetworkCredential(_settings.Smtp.Username, _settings.Smtp.Password);

        await client.SendMailAsync(message);
        _logger.LogInformation("Email '{Subject}' sent to {To} via SMTP.", subject, to);
    }

    private async Task SendSendGridAsync(string to, string subject, string html)
    {
        if (string.IsNullOrWhiteSpace(_settings.SendGrid.ApiKey))
            throw new InvalidOperationException("Email:SendGrid:ApiKey is not configured.");

        var payload = new
        {
            personalizations = new[] { new { to = new[] { new { email = to } } } },
            from = new { email = _settings.FromAddress, name = _settings.FromName },
            subject,
            content = new[] { new { type = "text/html", value = html } }
        };

        var client = _httpClientFactory.CreateClient("SendGrid");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.sendgrid.com/v3/mail/send")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.SendGrid.ApiKey);

        using var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"SendGrid returned {(int)response.StatusCode}: {body}");
        }
        _logger.LogInformation("Email '{Subject}' sent to {To} via SendGrid.", subject, to);
    }

    private async Task WritePickupAsync(string to, string subject, string html)
    {
        var dir = Path.IsPathRooted(_settings.PickupDirectory)
            ? _settings.PickupDirectory
            : Path.Combine(_env.ContentRootPath, _settings.PickupDirectory);
        Directory.CreateDirectory(dir);

        var safeTo = string.Concat(to.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '@' ? c : '_'));
        var file = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}_{safeTo}.html");
        var content = $"<!-- To: {WebUtility.HtmlEncode(to)} | Subject: {WebUtility.HtmlEncode(subject)} -->\n{html}";
        await File.WriteAllTextAsync(file, content);

        _logger.LogWarning("[Pickup email] To: {To} | Subject: {Subject} | Saved to {File}", to, subject, file);
    }
}

public static class EmailTemplates
{
    public static string Build(string companyName, string heading, string bodyHtml, string? buttonText = null, string? buttonUrl = null)
    {
        var company = WebUtility.HtmlEncode(companyName);
        var button = buttonText != null && buttonUrl != null
            ? $"""
               <p style="margin:28px 0;"><a href="{WebUtility.HtmlEncode(buttonUrl)}"
                  style="background:#4f46e5;color:#fff;padding:12px 22px;border-radius:8px;text-decoration:none;font-weight:600;">{WebUtility.HtmlEncode(buttonText)}</a></p>
               <p style="color:#6b7280;font-size:13px;">If the button does not work, copy this link into your browser:<br>
                  <span style="word-break:break-all;">{WebUtility.HtmlEncode(buttonUrl)}</span></p>
               """
            : "";

        return $"""
            <!DOCTYPE html>
            <html><body style="margin:0;background:#f3f4f6;font-family:Segoe UI,Arial,sans-serif;">
              <div style="max-width:560px;margin:32px auto;background:#fff;border-radius:12px;padding:32px;">
                <div style="font-weight:700;font-size:20px;color:#4f46e5;margin-bottom:24px;">{company}</div>
                <h2 style="margin:0 0 16px;color:#111827;">{WebUtility.HtmlEncode(heading)}</h2>
                <div style="color:#374151;line-height:1.6;">{bodyHtml}</div>
                {button}
              </div>
            </body></html>
            """;
    }
}
