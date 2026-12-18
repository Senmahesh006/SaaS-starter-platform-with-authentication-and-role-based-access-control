using System.ComponentModel.DataAnnotations;

namespace SaasStarter.Models;

/// <summary>Insert-only audit trail. Updates and deletes are rejected by ApplicationDbContext.</summary>
public class AuditLog
{
    public long Id { get; set; }

    /// <summary>The acting user, or null for anonymous actions (e.g. a failed login for an unknown email).</summary>
    public string? UserId { get; set; }

    [Required, StringLength(100)]
    public string Action { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Entity { get; set; }

    [StringLength(100)]
    public string? EntityId { get; set; }

    [StringLength(64)]
    public string? IpAddress { get; set; }

    /// <summary>Free-text detail, e.g. "Role changed from Member to Manager".</summary>
    [StringLength(1000)]
    public string? Details { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public static class AuditActions
{
    public const string Login = "Login";
    public const string LoginFailed = "LoginFailed";
    public const string Logout = "Logout";
    public const string Lockout = "Lockout";
    public const string Register = "Register";
    public const string EmailConfirmed = "EmailConfirmed";
    public const string PasswordChanged = "PasswordChanged";
    public const string PasswordReset = "PasswordReset";
    public const string PasswordResetSent = "PasswordResetSent";
    public const string TwoFactorEnabled = "TwoFactorEnabled";
    public const string TwoFactorDisabled = "TwoFactorDisabled";
    public const string ProfileUpdated = "ProfileUpdated";
    public const string RoleChanged = "RoleChanged";
    public const string UserActivated = "UserActivated";
    public const string UserDeactivated = "UserDeactivated";
    public const string UserUnlocked = "UserUnlocked";
    public const string TeamCreated = "TeamCreated";
    public const string TeamRenamed = "TeamRenamed";
    public const string TeamDeleted = "TeamDeleted";
    public const string TeamManagerAssigned = "TeamManagerAssigned";
    public const string TeamMemberRemoved = "TeamMemberRemoved";
    public const string TeamMemberJoined = "TeamMemberJoined";
    public const string InviteSent = "InviteSent";
    public const string InviteAccepted = "InviteAccepted";
    public const string InviteRevoked = "InviteRevoked";
    public const string SettingsUpdated = "SettingsUpdated";
    public const string AccessDenied = "AccessDenied";

    public static readonly string[] All =
    {
        Login, LoginFailed, Logout, Lockout, Register, EmailConfirmed, PasswordChanged, PasswordReset,
        PasswordResetSent, TwoFactorEnabled, TwoFactorDisabled, ProfileUpdated, RoleChanged, UserActivated,
        UserDeactivated, UserUnlocked, TeamCreated, TeamRenamed, TeamDeleted, TeamManagerAssigned, TeamMemberRemoved,
        TeamMemberJoined, InviteSent, InviteAccepted, InviteRevoked, SettingsUpdated, AccessDenied
    };
}
