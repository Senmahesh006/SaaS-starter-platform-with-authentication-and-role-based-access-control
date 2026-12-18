using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using QRCoder;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Profile;

public class EnableAuthenticatorModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly ISettingsService _settings;
    private readonly UrlEncoder _urlEncoder;

    public EnableAuthenticatorModel(UserManager<ApplicationUser> users, IAuditService audit,
        ISettingsService settings, UrlEncoder urlEncoder)
    {
        _users = users;
        _audit = audit;
        _settings = settings;
        _urlEncoder = urlEncoder;
    }

    public string SharedKey { get; set; } = "";
    public string QrCodeSvg { get; set; } = "";

    [BindProperty, Required, StringLength(7, MinimumLength = 6), Display(Name = "Verification code")]
    public string Code { get; set; } = "";

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        await LoadKeyAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        if (!ModelState.IsValid)
        {
            await LoadKeyAsync(user);
            return Page();
        }

        var code = Code.Replace(" ", string.Empty).Replace("-", string.Empty);
        var valid = await _users.VerifyTwoFactorTokenAsync(user, _users.Options.Tokens.AuthenticatorTokenProvider, code);
        if (!valid)
        {
            ModelState.AddModelError(nameof(Code), "That code is invalid. Check the time on your phone and try again.");
            await LoadKeyAsync(user);
            return Page();
        }

        await _users.SetTwoFactorEnabledAsync(user, true);
        await _audit.LogAsync(AuditActions.TwoFactorEnabled, nameof(ApplicationUser), user.Id);

        if (await _users.CountRecoveryCodesAsync(user) == 0)
        {
            var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            TempData["RecoveryCodes"] = codes?.ToArray() ?? Array.Empty<string>();
            TempData["StatusMessage"] = "Two-factor authentication is on. Save your recovery codes now.";
            return RedirectToPage("./RecoveryCodes");
        }

        TempData["StatusMessage"] = "Your authenticator app has been verified and two-factor authentication is on.";
        return RedirectToPage("./TwoFactor");
    }

    private async Task LoadKeyAsync(ApplicationUser user)
    {
        var key = await _users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _users.ResetAuthenticatorKeyAsync(user);
            key = await _users.GetAuthenticatorKeyAsync(user);
        }
        key ??= "";

        SharedKey = FormatKey(key);
        var issuer = (await _settings.GetAsync()).CompanyName;
        var uri = $"otpauth://totp/{_urlEncoder.Encode(issuer)}:{_urlEncoder.Encode(user.Email!)}" +
                  $"?secret={key}&issuer={_urlEncoder.Encode(issuer)}&digits=6";

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        QrCodeSvg = new SvgQRCode(data).GetGraphic(5);
    }

    private static string FormatKey(string key)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
            sb.Append(key.AsSpan(i, Math.Min(4, key.Length - i))).Append(' ');
        return sb.ToString().TrimEnd().ToLowerInvariant();
    }
}
