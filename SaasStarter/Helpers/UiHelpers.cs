using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Rendering;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Helpers;

public static class UiHelpers
{
    /// <summary>"active" when the current page path starts with the given prefix.</summary>
    public static string ActiveIf(this ViewContext ctx, string pagePrefix, bool exact = false)
    {
        var page = ctx.RouteData.Values["page"] as string ?? "";
        var match = exact ? string.Equals(page, pagePrefix, StringComparison.OrdinalIgnoreCase)
                          : page.StartsWith(pagePrefix, StringComparison.OrdinalIgnoreCase);
        return match ? "active" : "";
    }

    public static string DisplayName(this ClaimsPrincipal user) =>
        user.FindFirstValue(AppClaimsPrincipalFactory.FullNameClaim) ?? user.Identity?.Name ?? "User";

    public static string PrimaryRole(this ClaimsPrincipal user) =>
        user.IsInRole(Roles.Admin) ? Roles.Admin : user.IsInRole(Roles.Manager) ? Roles.Manager : Roles.Member;

    public static string Initials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 1
            ? parts[0][..1].ToUpperInvariant()
            : (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
    }

    public static string RoleBadge(string? role) => role switch
    {
        Roles.Admin => "badge-role badge-role-admin",
        Roles.Manager => "badge-role badge-role-manager",
        _ => "badge-role badge-role-member"
    };

    public static string ActionIcon(string action) => action switch
    {
        AuditActions.Login => "bi-box-arrow-in-right",
        AuditActions.Logout => "bi-box-arrow-left",
        AuditActions.LoginFailed => "bi-exclamation-triangle",
        AuditActions.Lockout => "bi-lock",
        AuditActions.AccessDenied => "bi-shield-exclamation",
        AuditActions.RoleChanged => "bi-person-badge",
        AuditActions.PasswordChanged or AuditActions.PasswordReset or AuditActions.PasswordResetSent => "bi-key",
        AuditActions.TwoFactorEnabled or AuditActions.TwoFactorDisabled => "bi-shield-lock",
        AuditActions.InviteSent or AuditActions.InviteAccepted or AuditActions.InviteRevoked => "bi-envelope",
        AuditActions.UserActivated or AuditActions.UserDeactivated => "bi-person-check",
        _ when action.StartsWith("Team") => "bi-people",
        _ => "bi-activity"
    };

    public static string ActionTone(string action) => action switch
    {
        AuditActions.LoginFailed or AuditActions.Lockout or AuditActions.AccessDenied or AuditActions.UserDeactivated
            or AuditActions.TeamDeleted => "tone-danger",
        AuditActions.Login or AuditActions.InviteAccepted or AuditActions.UserActivated or AuditActions.TeamMemberJoined
            => "tone-success",
        _ => "tone-neutral"
    };

    public static string TimeAgo(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalSeconds < 60) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}d ago";
        return utc.ToString("dd MMM yyyy");
    }
}
