using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SaasStarter.Data;
using SaasStarter.Services;

namespace SaasStarter.Tests;

public record SentEmail(string To, string Subject, string Html);

public class CapturingEmailSender : IEmailSender
{
    public ConcurrentQueue<SentEmail> Sent { get; } = new();

    public Task SendEmailAsync(string toEmail, string subject, string htmlBody)
    {
        Sent.Enqueue(new SentEmail(toEmail, subject, htmlBody));
        return Task.CompletedTask;
    }

    public SentEmail Last(string to, string subjectContains) =>
        Sent.Last(e => e.To.Equals(to, StringComparison.OrdinalIgnoreCase) && e.Subject.Contains(subjectContains));

    /// <summary>Extracts the call-to-action link (href of the button) from an email.</summary>
    public static string ExtractLink(SentEmail email)
    {
        var m = Regex.Match(email.Html, "href=\"(?<url>https?://[^\"]+)\"");
        if (!m.Success) throw new InvalidOperationException("No link in email: " + email.Subject);
        return WebUtility.HtmlDecode(m.Groups["url"].Value);
    }
}

/// <summary>Runs the real app against a throwaway SQLite database with the test accounts seeded.</summary>
public class AppFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"saasstarter-test-{Guid.NewGuid():N}.db");
    public CapturingEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={_dbPath}");
        builder.UseSetting("Seed:TestAccounts", "true");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(Emails);
        });
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    public async Task<T> WithDbAsync<T>(Func<ApplicationDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await action(db);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_dbPath); } catch { /* best effort */ }
    }
}

public static class BrowserExtensions
{
    public const string Password = "Test@12345";

    private static readonly Regex TokenRegex =
        new("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"(?<t>[^\"]+)\"", RegexOptions.Compiled);

    public static async Task<string> GetAntiforgeryTokenAsync(this HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        var html = await res.Content.ReadAsStringAsync();
        var m = TokenRegex.Match(html);
        if (!m.Success) throw new InvalidOperationException($"No antiforgery token on {url} (status {(int)res.StatusCode}).");
        return m.Groups["t"].Value;
    }

    /// <summary>GETs <paramref name="formPage"/> for a token, then POSTs the form to <paramref name="postUrl"/>.</summary>
    public static async Task<HttpResponseMessage> PostFormAsync(this HttpClient client, string formPage, string postUrl,
        Dictionary<string, string> fields)
    {
        var token = await client.GetAntiforgeryTokenAsync(formPage);
        var data = new Dictionary<string, string>(fields) { ["__RequestVerificationToken"] = token };
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(data));
    }

    public static async Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password = Password)
    {
        return await client.PostFormAsync("/Identity/Account/Login", "/Identity/Account/Login", new()
        {
            ["Input.Email"] = email,
            ["Input.Password"] = password,
            ["Input.RememberMe"] = "false"
        });
    }

    public static async Task<HttpClient> LoggedInAsync(this AppFactory factory, string email, string password = Password)
    {
        var client = factory.CreateBrowser();
        var res = await client.LoginAsync(email, password);
        if (res.StatusCode != HttpStatusCode.Redirect || res.Headers.Location?.ToString().Contains("/Dashboard") != true)
            throw new InvalidOperationException($"Login failed for {email}: {(int)res.StatusCode} {res.Headers.Location}");
        return client;
    }

    public static bool IsAccessDenied(this HttpResponseMessage res) =>
        res.StatusCode == HttpStatusCode.Redirect &&
        res.Headers.Location?.ToString().Contains("/Identity/Account/AccessDenied") == true;

    public static bool IsLoginRedirect(this HttpResponseMessage res) =>
        res.StatusCode == HttpStatusCode.Redirect &&
        res.Headers.Location?.ToString().Contains("/Identity/Account/Login") == true;
}

public static class Ids
{
    public static Task<string> UserIdAsync(this AppFactory f, string email) =>
        f.WithDbAsync(db => db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());

    public static Task<int> TeamIdAsync(this AppFactory f, string name) =>
        f.WithDbAsync(db => db.Teams.Where(t => t.Name == name).Select(t => t.Id).SingleAsync());
}
