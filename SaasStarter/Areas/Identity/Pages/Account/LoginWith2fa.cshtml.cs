using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class LoginWith2faModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly ILoginEvents _loginEvents;

    public LoginWith2faModel(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
        IAuditService audit, ILoginEvents loginEvents)
    {
        _signIn = signIn;
        _users = users;
        _audit = audit;
        _loginEvents = loginEvents;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }

    public class InputModel
    {
        [Required, StringLength(7, MinimumLength = 6), DataType(DataType.Text), Display(Name = "Authenticator code")]
        public string TwoFactorCode { get; set; } = "";

        [Display(Name = "Remember this device")]
        public bool RememberMachine { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(bool rememberMe, string? returnUrl = null)
    {
        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToPage("./Login");
        ReturnUrl = returnUrl;
        RememberMe = rememberMe;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(bool rememberMe, string? returnUrl = null)
    {
        RememberMe = rememberMe;
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return Page();

        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToPage("./Login");

        var code = Input.TwoFactorCode.Replace(" ", string.Empty).Replace("-", string.Empty);
        var wasLockedOut = await _users.IsLockedOutAsync(user);
        var result = await _signIn.TwoFactorAuthenticatorSignInAsync(code, rememberMe, Input.RememberMachine);

        if (result.Succeeded)
        {
            await _loginEvents.SignedInAsync(user, "Password + authenticator");
            return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Content("~/Dashboard"));
        }

        await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Invalid authenticator code", user.Id);
        if (result.IsLockedOut)
        {
            if (!wasLockedOut)
                await _audit.LogAsync(AuditActions.Lockout, nameof(ApplicationUser), user.Id, "Locked after repeated invalid 2FA codes", user.Id);
            return RedirectToPage("./Lockout");
        }

        ModelState.AddModelError(string.Empty, "Invalid authenticator code.");
        return Page();
    }
}
