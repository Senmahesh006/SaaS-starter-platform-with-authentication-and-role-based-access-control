using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class LoginWithRecoveryCodeModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAuditService _audit;
    private readonly ILoginEvents _loginEvents;

    public LoginWithRecoveryCodeModel(SignInManager<ApplicationUser> signIn, IAuditService audit, ILoginEvents loginEvents)
    {
        _signIn = signIn;
        _audit = audit;
        _loginEvents = loginEvents;
    }

    [BindProperty, Required, StringLength(20), Display(Name = "Recovery code")]
    public string RecoveryCode { get; set; } = "";
    public string? ReturnUrl { get; set; }

    public async Task<IActionResult> OnGetAsync(string? returnUrl = null)
    {
        if (await _signIn.GetTwoFactorAuthenticationUserAsync() == null) return RedirectToPage("./Login");
        ReturnUrl = returnUrl;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return Page();

        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToPage("./Login");

        var result = await _signIn.TwoFactorRecoveryCodeSignInAsync(RecoveryCode.Replace(" ", string.Empty));
        if (result.Succeeded)
        {
            await _loginEvents.SignedInAsync(user, "Password + recovery code");
            return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Content("~/Dashboard"));
        }

        await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Invalid recovery code", user.Id);
        if (result.IsLockedOut) return RedirectToPage("./Lockout");

        ModelState.AddModelError(string.Empty, "Invalid recovery code.");
        return Page();
    }
}
