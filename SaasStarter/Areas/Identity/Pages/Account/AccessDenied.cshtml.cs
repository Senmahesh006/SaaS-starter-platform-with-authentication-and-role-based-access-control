using Microsoft.AspNetCore.Mvc.RazorPages;

namespace SaasStarter.Areas.Identity.Pages.Account;

/// <summary>The denied request is audited by the cookie OnRedirectToAccessDenied event (see Program.cs).</summary>
public class AccessDeniedModel : PageModel
{
    public void OnGet() { }
}
