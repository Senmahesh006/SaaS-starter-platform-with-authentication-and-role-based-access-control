using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class ResendEmailConfirmationModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAccountEmails _accountEmails;

    public ResendEmailConfirmationModel(UserManager<ApplicationUser> users, IAccountEmails accountEmails)
    {
        _users = users;
        _accountEmails = accountEmails;
    }

    [BindProperty, Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var user = await _users.FindByEmailAsync(Email);
        if (user is { EmailConfirmed: false, IsActive: true })
            await _accountEmails.SendEmailConfirmationAsync(user);

        // Same response whether or not the account exists.
        TempData["StatusMessage"] = "If an unconfirmed account exists for that email, a new confirmation link is on its way.";
        return RedirectToPage("./Login");
    }
}
