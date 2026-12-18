using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Admin;

public class SettingsModel : PageModel
{
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;

    public SettingsModel(ISettingsService settings, IAuditService audit)
    {
        _settings = settings;
        _audit = audit;
    }

    [BindProperty] public InputModel Input { get; set; } = new();

    public class InputModel
    {
        [Required, StringLength(100, MinimumLength = 2), Display(Name = "Company name")]
        public string CompanyName { get; set; } = "";

        [StringLength(500), Display(Name = "Logo URL")]
        public string? LogoUrl { get; set; }

        [Required, Display(Name = "Default role for self-registration")]
        public string DefaultRole { get; set; } = Roles.Member;

        [Range(SettingsService.MinimumPasswordLength, 128), Display(Name = "Minimum password length")]
        public int PasswordMinLength { get; set; } = 8;

        [Display(Name = "Require an uppercase letter")] public bool PasswordRequireUppercase { get; set; }
        [Display(Name = "Require a lowercase letter")] public bool PasswordRequireLowercase { get; set; }
        [Display(Name = "Require a digit")] public bool PasswordRequireDigit { get; set; }
        [Display(Name = "Require a symbol")] public bool PasswordRequireSymbol { get; set; }
    }

    public async Task OnGetAsync()
    {
        var s = await _settings.GetAsync();
        Input = new InputModel
        {
            CompanyName = s.CompanyName,
            LogoUrl = s.LogoUrl,
            DefaultRole = s.DefaultRole,
            PasswordMinLength = s.PasswordMinLength,
            PasswordRequireUppercase = s.PasswordRequireUppercase,
            PasswordRequireLowercase = s.PasswordRequireLowercase,
            PasswordRequireDigit = s.PasswordRequireDigit,
            PasswordRequireSymbol = s.PasswordRequireSymbol
        };
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!SettingsService.AllowedDefaultRoles.Contains(Input.DefaultRole))
            ModelState.AddModelError("Input.DefaultRole", "The default role must be Member or Manager.");

        var logo = Input.LogoUrl?.Trim();
        if (!string.IsNullOrEmpty(logo) && !IsSafeLogoUrl(logo))
            ModelState.AddModelError("Input.LogoUrl", "Enter an https:// URL or a site-relative path starting with /.");

        if (!ModelState.IsValid) return Page();

        await _settings.SaveAsync(new AppSettings(
            Input.CompanyName.Trim(), string.IsNullOrEmpty(logo) ? null : logo, Input.DefaultRole,
            Input.PasswordMinLength, Input.PasswordRequireUppercase, Input.PasswordRequireLowercase,
            Input.PasswordRequireDigit, Input.PasswordRequireSymbol));

        await _audit.LogAsync(AuditActions.SettingsUpdated, nameof(SystemSetting), null,
            $"Company '{Input.CompanyName.Trim()}', default role {Input.DefaultRole}, password min {Input.PasswordMinLength} " +
            $"(upper:{Input.PasswordRequireUppercase}, lower:{Input.PasswordRequireLowercase}, digit:{Input.PasswordRequireDigit}, symbol:{Input.PasswordRequireSymbol})");
        TempData["StatusMessage"] = "Settings saved.";
        return RedirectToPage();
    }

    private static bool IsSafeLogoUrl(string url)
    {
        if (url.StartsWith('/') && !url.StartsWith("//")) return true;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }
}
