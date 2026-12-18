using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Profile;

public class TwoFactorModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAuditService _audit;

    public TwoFactorModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, IAuditService audit)
    {
        _users = users;
        _signIn = signIn;
        _audit = audit;
    }

    public bool Is2faEnabled { get; set; }
    public bool HasAuthenticator { get; set; }
    public int RecoveryCodesLeft { get; set; }
    public bool IsMachineRemembered { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        Is2faEnabled = await _users.GetTwoFactorEnabledAsync(user);
        HasAuthenticator = await _users.GetAuthenticatorKeyAsync(user) != null;
        RecoveryCodesLeft = await _users.CountRecoveryCodesAsync(user);
        IsMachineRemembered = await _signIn.IsTwoFactorClientRememberedAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostDisableAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var result = await _users.SetTwoFactorEnabledAsync(user, false);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = "Could not disable two-factor authentication.";
            return RedirectToPage();
        }
        await _audit.LogAsync(AuditActions.TwoFactorDisabled, nameof(ApplicationUser), user.Id);
        await _signIn.RefreshSignInAsync(user);
        TempData["StatusMessage"] = "Two-factor authentication has been disabled.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostResetAuthenticatorAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        await _users.SetTwoFactorEnabledAsync(user, false);
        await _users.ResetAuthenticatorKeyAsync(user);
        await _audit.LogAsync(AuditActions.TwoFactorDisabled, nameof(ApplicationUser), user.Id, "Authenticator key reset");
        await _signIn.RefreshSignInAsync(user);
        TempData["StatusMessage"] = "Your authenticator key has been reset. Set up your authenticator app again.";
        return RedirectToPage("./EnableAuthenticator");
    }

    public async Task<IActionResult> OnPostForgetBrowserAsync()
    {
        await _signIn.ForgetTwoFactorClientAsync();
        TempData["StatusMessage"] = "This browser will ask for a 2FA code next time you sign in.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostGenerateRecoveryCodesAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!await _users.GetTwoFactorEnabledAsync(user))
        {
            TempData["ErrorMessage"] = "Enable two-factor authentication before generating recovery codes.";
            return RedirectToPage();
        }

        var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        TempData["RecoveryCodes"] = codes?.ToArray() ?? Array.Empty<string>();
        return RedirectToPage("./RecoveryCodes");
    }
}
