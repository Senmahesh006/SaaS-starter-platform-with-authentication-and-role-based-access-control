using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using SaasStarter.Models;
using SaasStarter.Services;

namespace SaasStarter.Authorization;

/// <summary>
/// Resource-based requirement: Admins pass for everything; Managers pass only for the team they manage
/// (resource = <see cref="Team"/>) or for users who belong to that team (resource = <see cref="ApplicationUser"/>).
/// Members never pass.
/// </summary>
public class SameTeamRequirement : IAuthorizationRequirement { }

public class SameTeamUserHandler : AuthorizationHandler<SameTeamRequirement, ApplicationUser>
{
    private readonly ITeamService _teams;
    public SameTeamUserHandler(ITeamService teams) => _teams = teams;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        SameTeamRequirement requirement, ApplicationUser resource)
    {
        if (context.User.IsInRole(Roles.Admin))
        {
            context.Succeed(requirement);
            return;
        }
        if (!context.User.IsInRole(Roles.Manager)) return;

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return;

        var team = await _teams.GetManagedTeamAsync(userId);
        if (team != null && resource.TeamId == team.Id)
            context.Succeed(requirement);
    }
}

public class SameTeamTeamHandler : AuthorizationHandler<SameTeamRequirement, Team>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context,
        SameTeamRequirement requirement, Team resource)
    {
        if (context.User.IsInRole(Roles.Admin))
        {
            context.Succeed(requirement);
        }
        else if (context.User.IsInRole(Roles.Manager))
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId != null && resource.ManagerId == userId)
                context.Succeed(requirement);
        }
        return Task.CompletedTask;
    }
}
