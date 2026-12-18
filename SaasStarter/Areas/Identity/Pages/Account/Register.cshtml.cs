using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class RegisterModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly ITeamService _teams;
    private readonly ISettingsService _settings;
    private readonly IAccountEmails _accountEmails;
    private readonly IAuditService _audit;

    public RegisterModel(UserManager<ApplicationUser> users, ITeamService teams, ISettingsService settings,
        IAccountEmails accountEmails, IAuditService audit)
    {
        _users = users;
        _teams = teams;
        _settings = settings;
        _accountEmails = accountEmails;
        _audit = audit;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? Invite { get; set; }
    public string? ReturnUrl { get; set; }
    public string? InviteTeamName { get; set; }
    public bool InviteInvalid { get; set; }
    public string PasswordHint { get; set; } = "";

    public class InputModel
    {
        [Required, StringLength(100, MinimumLength = 2), Display(Name = "Full name")]
        public string FullName { get; set; } = "";

        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = "";

        [Required, DataType(DataType.Password), StringLength(128)]
        public string Password { get; set; } = "";

        [Required, DataType(DataType.Password), Display(Name = "Confirm password")]
        [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
        public string ConfirmPassword { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Dashboard/Index", new { area = "" });

        ReturnUrl = returnUrl;
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        var invitation = await LoadAsync();

        if (!string.IsNullOrEmpty(Invite))
        {
            if (invitation == null)
                ModelState.AddModelError(string.Empty, "This invitation is no longer valid.");
            else if (!string.Equals(invitation.Email, (Input.Email ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                ModelState.AddModelError("Input.Email", "Use the email address the invitation was sent to.");
        }

        if (!ModelState.IsValid) return Page();

        var settings = await _settings.GetAsync();
        var email = Input.Email!.Trim();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = Input.FullName.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            TeamId = invitation?.TeamId,
            // Following an emailed invite link already proves ownership of the address.
            EmailConfirmed = invitation != null
        };

        var result = await _users.CreateAsync(user, Input.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                // Don't reveal which emails are registered beyond Identity's generic duplicate message.
                ModelState.AddModelError(error.Code.StartsWith("Password") ? "Input.Password" : string.Empty, error.Description);
            }
            return Page();
        }

        // Invited users always join as Members; self-registered users get the configured default role (Member by default).
        var role = invitation != null ? Roles.Member : settings.DefaultRole;
        await _users.AddToRoleAsync(user, role);
        await _audit.LogAsync(AuditActions.Register, nameof(ApplicationUser), user.Id,
            invitation != null ? $"Registered via invitation to '{invitation.Team?.Name}' as {role}" : $"Self-registered as {role}",
            user.Id);

        if (invitation != null)
        {
            await _teams.AcceptInvitationAsync(invitation, user);
            TempData["StatusMessage"] = $"Welcome to {invitation.Team?.Name}! Your account is ready — sign in below.";
            return RedirectToPage("./Login");
        }

        await _accountEmails.SendEmailConfirmationAsync(user);
        return RedirectToPage("./RegisterConfirmation", new { email = user.Email });
    }

    private async Task<Invitation?> LoadAsync()
    {
        var s = await _settings.GetAsync();
        PasswordHint = PasswordRules.Describe(s);

        if (string.IsNullOrEmpty(Invite)) return null;

        var invitation = await _teams.FindValidInvitationAsync(Invite);
        if (invitation == null)
        {
            InviteInvalid = true;
            return null;
        }
        InviteTeamName = invitation.Team?.Name;
        if (string.IsNullOrEmpty(Input.Email)) Input.Email = invitation.Email;
        return invitation;
    }
}
