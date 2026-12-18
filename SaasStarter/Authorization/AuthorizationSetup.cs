using Microsoft.AspNetCore.Authorization;
using SaasStarter.Models;

namespace SaasStarter.Authorization;

public static class AuthorizationSetup
{
    public static IServiceCollection AddAppAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policies.AdminOnly, p => p.RequireAuthenticatedUser().RequireRole(Roles.Admin));
            options.AddPolicy(Policies.ManagerOrAdmin, p => p.RequireAuthenticatedUser().RequireRole(Roles.Manager, Roles.Admin));
            options.AddPolicy(Policies.SameTeam, p => p.RequireAuthenticatedUser().AddRequirements(new SameTeamRequirement()));

            // Everything requires a signed-in user unless explicitly marked [AllowAnonymous].
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });

        services.AddScoped<IAuthorizationHandler, SameTeamUserHandler>();
        services.AddSingleton<IAuthorizationHandler, SameTeamTeamHandler>();
        return services;
    }
}
