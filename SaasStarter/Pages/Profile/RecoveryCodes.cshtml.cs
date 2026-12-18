using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace SaasStarter.Pages.Profile;

public class RecoveryCodesModel : PageModel
{
    public string[] Codes { get; set; } = Array.Empty<string>();

    public IActionResult OnGet()
    {
        if (TempData["RecoveryCodes"] is not string[] codes || codes.Length == 0)
            return RedirectToPage("./TwoFactor");
        Codes = codes;
        return Page();
    }
}
