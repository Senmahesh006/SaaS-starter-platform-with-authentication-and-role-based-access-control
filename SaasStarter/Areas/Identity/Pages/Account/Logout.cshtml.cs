using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Areas.Identity.Pages.Account;

public class LogoutModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAuditService _audit;

    public LogoutModel(SignInManager<ApplicationUser> signIn, IAuditService audit)
    {
        _signIn = signIn;
        _audit = audit;
    }

    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? Page() : RedirectToPage("./Login");

    public async Task<IActionResult> OnPostAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId != null)
            await _audit.LogAsync(AuditActions.Logout, nameof(ApplicationUser), userId, null, userId);

        await _signIn.SignOutAsync();
        TempData["StatusMessage"] = "You have been signed out.";
        return RedirectToPage("./Login");
    }
}
