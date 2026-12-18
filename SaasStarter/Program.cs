using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SaasStarter.Authorization;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

// ---------- Data ----------
services.AddApplicationDatabase(builder.Configuration);
services.AddMemoryCache();
services.AddHttpContextAccessor();
services.AddHttpClient();

// ---------- Identity ----------
services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.SignIn.RequireConfirmedEmail = true;
        options.User.RequireUniqueEmail = true;

        // Password complexity is enforced by SettingsPasswordValidator (defaults: 8+ chars, upper, lower, digit, symbol)
        // so administrators can tighten the rules from System Settings at runtime.
        options.Password.RequiredLength = 1;
        options.Password.RequiredUniqueChars = 1;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

        options.Tokens.EmailConfirmationTokenProvider = EmailConfirmationTokenProvider.ProviderName;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager<AppSignInManager>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
    .AddPasswordValidator<SettingsPasswordValidator>()
    .AddDefaultTokenProviders()
    .AddTokenProvider<EmailConfirmationTokenProvider>(EmailConfirmationTokenProvider.ProviderName);

// Password reset (default provider) links are valid for 1 hour.
services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));
services.Configure<EmailConfirmationTokenProviderOptions>(_ => { });
// Re-validate the cookie against the database every minute: picks up role changes and kicks out deactivated users.
services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.LogoutPath = "/Identity/Account/Logout";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Cookie.Name = "SaasStarter.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    // 30-minute idle timeout. "Remember me" issues a persistent cookie that lasts 14 days instead.
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    options.SlidingExpiration = true;
    options.Events.OnSigningIn = ctx =>
    {
        if (ctx.Properties.IsPersistent)
            ctx.Properties.ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = async ctx =>
    {
        var audit = ctx.HttpContext.RequestServices.GetRequiredService<IAuditService>();
        var req = ctx.Request;
        await audit.LogAsync(AuditActions.AccessDenied, "Page", null,
            $"{req.Method} {req.Path}{req.QueryString}");
        ctx.Response.Redirect(ctx.RedirectUri);
    };
});

services.Configure<CookieTempDataProviderOptions>(o => o.Cookie.SecurePolicy = CookieSecurePolicy.Always);
services.AddAntiforgery(o =>
{
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.HttpOnly = true;
});

// ---------- Authorization ----------
services.AddAppAuthorization();

// ---------- App services ----------
services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
services.AddTransient<IEmailSender, EmailSender>();
services.AddScoped<IAuditService, AuditService>();
services.AddScoped<ISettingsService, SettingsService>();
services.AddScoped<INotificationService, NotificationService>();
services.AddScoped<ITeamService, TeamService>();
services.AddScoped<IAccountEmails, AccountEmails>();
services.AddScoped<ILoginEvents, LoginEvents>();

services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Admin", Policies.AdminOnly);
    options.Conventions.AuthorizeFolder("/Team", Policies.ManagerOrAdmin);
    options.Conventions.AuthorizeFolder("/Dashboard");
    options.Conventions.AuthorizeFolder("/Profile");
    options.Conventions.AuthorizeFolder("/Notifications");
    options.Conventions.AuthorizeFolder("/Activity");
    options.Conventions.AllowAnonymousToPage("/Index");
    options.Conventions.AllowAnonymousToPage("/Error");
    options.Conventions.AllowAnonymousToAreaFolder("Identity", "/Account");
});

services.AddHsts(o =>
{
    o.MaxAge = TimeSpan.FromDays(365);
    o.IncludeSubDomains = true;
});

var app = builder.Build();

// ---------- Pipeline ----------
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();

await DbSeeder.SeedAsync(app.Services);

app.Run();

public partial class Program { }
