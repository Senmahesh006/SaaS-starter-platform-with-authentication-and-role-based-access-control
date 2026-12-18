using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class ResetPasswordModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly ISettingsService _settings;

    public ResetPasswordModel(UserManager<ApplicationUser> users, IAuditService audit,
        INotificationService notifications, ISettingsService settings)
    {
        _users = users;
        _audit = audit;
        _notifications = notifications;
        _settings = settings;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    public string PasswordHint { get; set; } = "";

    public class InputModel
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = "";

        [Required, DataType(DataType.Password), StringLength(128), Display(Name = "New password")]
        public string Password { get; set; } = "";

        [Required, DataType(DataType.Password), Display(Name = "Confirm password")]
        [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
        public string ConfirmPassword { get; set; } = "";

        [Required]
        public string Code { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync(string? code = null, string? email = null)
    {
        if (string.IsNullOrEmpty(code))
        {
            TempData["ErrorMessage"] = "A reset code is required. Use the link from your email.";
            return RedirectToPage("./ForgotPassword");
        }
        Input = new InputModel { Code = code, Email = email ?? "" };
        PasswordHint = PasswordRules.Describe(await _settings.GetAsync());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        PasswordHint = PasswordRules.Describe(await _settings.GetAsync());
        if (!ModelState.IsValid) return Page();

        var user = await _users.FindByEmailAsync(Input.Email);
        if (user == null)
            return RedirectToPage("./ResetPasswordConfirmation"); // don't reveal existence

        IdentityResult result;
        try
        {
            var token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(Input.Code));
            result = await _users.ResetPasswordAsync(user, token, Input.Password);
        }
        catch (FormatException)
        {
            result = IdentityResult.Failed(new IdentityError { Code = "InvalidToken", Description = "Invalid token." });
        }

        if (result.Succeeded)
        {
            await _audit.LogAsync(AuditActions.PasswordReset, nameof(ApplicationUser), user.Id, "Reset via email link", user.Id);
            await _notifications.NotifyAsync(user, "Your password was changed",
                "Your password was reset using a reset link. If this wasn't you, contact your administrator immediately.");
            return RedirectToPage("./ResetPasswordConfirmation");
        }

        foreach (var error in result.Errors)
        {
            var message = error.Code == "InvalidToken"
                ? "This reset link is invalid or has expired (links are valid for 1 hour). Request a new one."
                : error.Description;
            ModelState.AddModelError(string.Empty, message);
        }
        return Page();
    }
}
