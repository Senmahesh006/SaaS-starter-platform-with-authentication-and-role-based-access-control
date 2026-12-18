using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class ForgotPasswordModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAccountEmails _accountEmails;
    private readonly IAuditService _audit;

    public ForgotPasswordModel(UserManager<ApplicationUser> users, IAccountEmails accountEmails, IAuditService audit)
    {
        _users = users;
        _accountEmails = accountEmails;
        _audit = audit;
    }

    [BindProperty, Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var user = await _users.FindByEmailAsync(Email);
        if (user is { IsActive: true } && await _users.IsEmailConfirmedAsync(user))
        {
            await _accountEmails.SendPasswordResetAsync(user);
            await _audit.LogAsync(AuditActions.PasswordResetSent, nameof(ApplicationUser), user.Id, "Requested by user", user.Id);
        }

        // Don't reveal whether the account exists.
        return RedirectToPage("./ForgotPasswordConfirmation");
    }
}
