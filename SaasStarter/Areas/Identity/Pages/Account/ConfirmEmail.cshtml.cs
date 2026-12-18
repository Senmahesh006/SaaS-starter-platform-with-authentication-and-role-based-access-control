using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class ConfirmEmailModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;

    public ConfirmEmailModel(UserManager<ApplicationUser> users, IAuditService audit)
    {
        _users = users;
        _audit = audit;
    }

    public bool Succeeded { get; set; }

    public async Task<IActionResult> OnGetAsync(string? userId, string? code)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
            return RedirectToPage("./Login");

        var user = await _users.FindByIdAsync(userId);
        if (user == null) return Page();

        try
        {
            var token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            var result = await _users.ConfirmEmailAsync(user, token);
            Succeeded = result.Succeeded;
        }
        catch (FormatException)
        {
            Succeeded = false;
        }

        if (Succeeded)
            await _audit.LogAsync(AuditActions.EmailConfirmed, nameof(ApplicationUser), user.Id, null, user.Id);
        return Page();
    }
}
