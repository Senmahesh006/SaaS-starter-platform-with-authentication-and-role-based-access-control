using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class LoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly ILoginEvents _loginEvents;

    public LoginModel(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
        IAuditService audit, ILoginEvents loginEvents)
    {
        _signIn = signIn;
        _users = users;
        _audit = audit;
        _loginEvents = loginEvents;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    public string? ReturnUrl { get; set; }
    public bool ShowResendConfirmation { get; set; }

    public class InputModel
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = "";

        [Required, DataType(DataType.Password), StringLength(128)]
        public string Password { get; set; } = "";

        [Display(Name = "Remember me")]
        public bool RememberMe { get; set; }
    }

    public IActionResult OnGet(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Dashboard/Index", new { area = "" });
        ReturnUrl = returnUrl;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/Dashboard");

        if (!ModelState.IsValid) return Page();

        var user = await _users.FindByEmailAsync(Input.Email);
        if (user == null)
        {
            await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), null, $"Unknown email: {Input.Email}");
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return Page();
        }

        var wasLockedOut = await _users.IsLockedOutAsync(user);
        var result = await _signIn.PasswordSignInAsync(user, Input.Password, Input.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            await _loginEvents.SignedInAsync(user, "Password");
            return LocalRedirect(returnUrl!);
        }

        if (result.RequiresTwoFactor)
            return RedirectToPage("./LoginWith2fa", new { ReturnUrl, Input.RememberMe });

        if (result.IsLockedOut)
        {
            if (wasLockedOut)
            {
                await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Attempt while locked out", user.Id);
            }
            else
            {
                await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Invalid password", user.Id);
                await _audit.LogAsync(AuditActions.Lockout, nameof(ApplicationUser), user.Id,
                    "Locked for 15 minutes after 5 failed attempts", user.Id);
            }
            return RedirectToPage("./Lockout");
        }

        if (result.IsNotAllowed)
        {
            // Sign-in was refused before the password was checked (deactivated or unconfirmed).
            // Only explain why if the password is correct; otherwise count it as a normal failure.
            if (await _users.CheckPasswordAsync(user, Input.Password))
            {
                if (!user.IsActive)
                {
                    await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Account deactivated", user.Id);
                    ModelState.AddModelError(string.Empty, "Your account has been deactivated. Please contact your administrator.");
                }
                else
                {
                    await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Email not confirmed", user.Id);
                    ModelState.AddModelError(string.Empty, "Please confirm your email address before signing in. Check your inbox for the confirmation link.");
                    ShowResendConfirmation = true;
                }
                return Page();
            }

            await _users.AccessFailedAsync(user);
        }

        await _audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "Invalid password", user.Id);
        if (!wasLockedOut && await _users.IsLockedOutAsync(user))
        {
            await _audit.LogAsync(AuditActions.Lockout, nameof(ApplicationUser), user.Id,
                "Locked for 15 minutes after 5 failed attempts", user.Id);
            return RedirectToPage("./Lockout");
        }

        ModelState.AddModelError(string.Empty, "Invalid email or password.");
        return Page();
    }
}
