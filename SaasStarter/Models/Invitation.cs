using System.ComponentModel.DataAnnotations;

namespace SaasStarter.Models;

public enum InvitationStatus
{
    Pending = 0,
    Accepted = 1,
    Expired = 2
}

public class Invitation
{
    public int Id { get; set; }

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    public int TeamId { get; set; }
    public Team? Team { get; set; }

    [Required, StringLength(100)]
    public string Token { get; set; } = string.Empty;

    public string? InvitedById { get; set; }
    public ApplicationUser? InvitedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }

    public InvitationStatus Status { get; set; } = InvitationStatus.Pending;

    /// <summary>Pending invitations past their expiry date are effectively expired.</summary>
    public InvitationStatus EffectiveStatus =>
        Status == InvitationStatus.Pending && ExpiresAt <= DateTime.UtcNow ? InvitationStatus.Expired : Status;
}
