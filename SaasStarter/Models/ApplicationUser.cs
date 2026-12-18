using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace SaasStarter.Models;

public class ApplicationUser : IdentityUser
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = string.Empty;

    [StringLength(500)]
    public string? ProfilePhotoUrl { get; set; }

    public bool IsActive { get; set; } = true;

    public int? TeamId { get; set; }
    public Team? Team { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
