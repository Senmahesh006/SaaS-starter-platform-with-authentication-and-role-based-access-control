using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaasStarter.Data;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Pages.Profile;

public class IndexModel : PageModel
{
    private const long MaxPhotoBytes = 2 * 1024 * 1024;
    private static readonly Dictionary<string, byte[]> ImageSignatures = new()
    {
        [".jpg"] = new byte[] { 0xFF, 0xD8, 0xFF },
        [".jpeg"] = new byte[] { 0xFF, 0xD8, 0xFF },
        [".png"] = new byte[] { 0x89, 0x50, 0x4E, 0x47 },
        [".webp"] = new byte[] { 0x52, 0x49, 0x46, 0x46 }, // "RIFF"
    };

    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAuditService _audit;
    private readonly IWebHostEnvironment _env;
    private readonly ApplicationDbContext _db;

    public IndexModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        IAuditService audit, IWebHostEnvironment env, ApplicationDbContext db)
    {
        _users = users;
        _signIn = signIn;
        _audit = audit;
        _env = env;
        _db = db;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    public string Email { get; set; } = "";
    public string? PhotoUrl { get; set; }
    public string Role { get; set; } = "";
    public string? TeamName { get; set; }
    public DateTime MemberSince { get; set; }

    public class InputModel
    {
        [Required, StringLength(100, MinimumLength = 2), Display(Name = "Full name")]
        public string FullName { get; set; } = "";

        [Phone, StringLength(30), Display(Name = "Phone number")]
        public string? PhoneNumber { get; set; }

        [Display(Name = "Profile photo")]
        public IFormFile? Photo { get; set; }
    }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        await LoadAsync(user);
        Input.FullName = user.FullName;
        Input.PhoneNumber = user.PhoneNumber;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        if (Input.Photo != null)
            await ValidatePhotoAsync(Input.Photo);

        if (!ModelState.IsValid)
        {
            await LoadAsync(user);
            return Page();
        }

        user.FullName = Input.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(Input.PhoneNumber) ? null : Input.PhoneNumber.Trim();

        string? oldPhoto = null;
        if (Input.Photo != null)
        {
            oldPhoto = user.ProfilePhotoUrl;
            user.ProfilePhotoUrl = await SavePhotoAsync(Input.Photo);
        }

        var result = await _users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            await LoadAsync(user);
            return Page();
        }
        DeleteLocalPhoto(oldPhoto);

        await _signIn.RefreshSignInAsync(user); // refresh the display-name claim
        await _audit.LogAsync(AuditActions.ProfileUpdated, nameof(ApplicationUser), user.Id);
        TempData["StatusMessage"] = "Your profile has been updated.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemovePhotoAsync()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        DeleteLocalPhoto(user.ProfilePhotoUrl);
        user.ProfilePhotoUrl = null;
        await _users.UpdateAsync(user);
        await _audit.LogAsync(AuditActions.ProfileUpdated, nameof(ApplicationUser), user.Id, "Removed profile photo");
        TempData["StatusMessage"] = "Profile photo removed.";
        return RedirectToPage();
    }

    private async Task LoadAsync(ApplicationUser user)
    {
        Email = user.Email ?? "";
        PhotoUrl = user.ProfilePhotoUrl;
        Role = (await _users.GetRolesAsync(user)).FirstOrDefault() ?? Roles.Member;
        MemberSince = user.CreatedAt;
        if (user.TeamId != null)
            TeamName = (await _db.Teams.FindAsync(user.TeamId))?.Name;
    }

    private async Task ValidatePhotoAsync(IFormFile file)
    {
        const string key = "Input.Photo";
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ImageSignatures.TryGetValue(ext, out var signature))
        {
            ModelState.AddModelError(key, "Upload a JPG, PNG or WebP image.");
            return;
        }
        if (file.Length == 0 || file.Length > MaxPhotoBytes)
        {
            ModelState.AddModelError(key, "The photo must be smaller than 2 MB.");
            return;
        }

        var header = new byte[signature.Length];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAsync(header);
        if (read < signature.Length || !header.SequenceEqual(signature))
            ModelState.AddModelError(key, "The file is not a valid image.");
    }

    private async Task<string> SavePhotoAsync(IFormFile file)
    {
        var dir = Path.Combine(_env.WebRootPath, "uploads", "avatars");
        Directory.CreateDirectory(dir);
        var name = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        await using var fs = System.IO.File.Create(Path.Combine(dir, name));
        await file.CopyToAsync(fs);
        return $"/uploads/avatars/{name}";
    }

    private void DeleteLocalPhoto(string? url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("/uploads/avatars/")) return;
        var path = Path.Combine(_env.WebRootPath, "uploads", "avatars", Path.GetFileName(url));
        if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
    }
}
