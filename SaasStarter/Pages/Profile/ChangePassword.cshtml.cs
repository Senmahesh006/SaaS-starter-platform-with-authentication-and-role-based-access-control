using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Profile;

public class ChangePasswordModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly ISettingsService _settings;

    public ChangePasswordModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        IAuditService audit, INotificationService notifications, ISettingsService settings)
    {
        _users = users;
        _signIn = signIn;
        _audit = audit;
        _notifications = notifications;
        _settings = settings;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    public string PasswordHint { get; set; } = "";

    public class InputModel
    {
        [Required, DataType(DataType.Password), Display(Name = "Current password")]
        public string OldPassword { get; set; } = "";

        [Required, DataType(DataType.Password), StringLength(128), Display(Name = "New password")]
        public string NewPassword { get; set; } = "";

        [Required, DataType(DataType.Password), Display(Name = "Confirm new password")]
        [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
        public string ConfirmPassword { get; set; } = "";
    }

    public async Task OnGetAsync() => PasswordHint = PasswordRules.Describe(await _settings.GetAsync());

    public async Task<IActionResult> OnPostAsync()
    {
        PasswordHint = PasswordRules.Describe(await _settings.GetAsync());
        if (!ModelState.IsValid) return Page();

        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var result = await _users.ChangePasswordAsync(user, Input.OldPassword, Input.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Code == "PasswordMismatch" ? "Input.OldPassword" : string.Empty,
                    e.Code == "PasswordMismatch" ? "Your current password is incorrect." : e.Description);
            return Page();
        }

        await _signIn.RefreshSignInAsync(user);
        await _audit.LogAsync(AuditActions.PasswordChanged, nameof(ApplicationUser), user.Id);
        await _notifications.NotifyAsync(user, "Your password was changed",
            "Your account password was just changed. If you didn't do this, reset your password and contact your administrator.");
        TempData["StatusMessage"] = "Your password has been changed.";
        return RedirectToPage();
    }
}
