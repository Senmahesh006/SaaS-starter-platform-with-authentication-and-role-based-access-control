using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SaasStarter.Models;

namespace SaasStarter.Services;

/// <summary>Blocks deactivated users (IsActive = false) at every sign-in path, including 2FA and remember-me refresh.</summary>
public class AppSignInManager : SignInManager<ApplicationUser>
{
    public AppSignInManager(UserManager<ApplicationUser> userManager, IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory, IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<ApplicationUser>> logger, IAuthenticationSchemeProvider schemes,
        IUserConfirmation<ApplicationUser> confirmation)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation) { }

    public override async Task<bool> CanSignInAsync(ApplicationUser user)
    {
        if (!user.IsActive) return false;
        return await base.CanSignInAsync(user);
    }

    public override async Task<ApplicationUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal)
    {
        var user = await base.ValidateSecurityStampAsync(principal);
        return user is { IsActive: true } ? user : null;
    }
}

/// <summary>Adds the display name to the auth cookie so the layout can show it without a DB call.</summary>
public class AppClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
{
    public const string FullNameClaim = "full_name";

    public AppClaimsPrincipalFactory(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager,
        IOptions<IdentityOptions> options) : base(userManager, roleManager, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(FullNameClaim, user.FullName ?? user.Email ?? ""));
        return identity;
    }
}

/// <summary>Enforces the password rules configured in System Settings (never weaker than 8 characters).</summary>
public class SettingsPasswordValidator : IPasswordValidator<ApplicationUser>
{
    private readonly ISettingsService _settings;

    public SettingsPasswordValidator(ISettingsService settings) => _settings = settings;

    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        password ??= "";
        var s = await _settings.GetAsync();
        var errors = new List<IdentityError>();

        if (password.Length < s.PasswordMinLength)
            errors.Add(new IdentityError { Code = "PasswordTooShort", Description = $"Passwords must be at least {s.PasswordMinLength} characters." });
        if (s.PasswordRequireUppercase && !password.Any(char.IsUpper))
            errors.Add(new IdentityError { Code = "PasswordRequiresUpper", Description = "Passwords must have at least one uppercase letter (A-Z)." });
        if (s.PasswordRequireLowercase && !password.Any(char.IsLower))
            errors.Add(new IdentityError { Code = "PasswordRequiresLower", Description = "Passwords must have at least one lowercase letter (a-z)." });
        if (s.PasswordRequireDigit && !password.Any(char.IsDigit))
            errors.Add(new IdentityError { Code = "PasswordRequiresDigit", Description = "Passwords must have at least one digit (0-9)." });
        if (s.PasswordRequireSymbol && password.All(char.IsLetterOrDigit))
            errors.Add(new IdentityError { Code = "PasswordRequiresNonAlphanumeric", Description = "Passwords must have at least one symbol." });

        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray());
    }
}

public static class PasswordRules
{
    public static string Describe(AppSettings s)
    {
        var parts = new List<string> { $"at least {s.PasswordMinLength} characters" };
        if (s.PasswordRequireUppercase) parts.Add("an uppercase letter");
        if (s.PasswordRequireLowercase) parts.Add("a lowercase letter");
        if (s.PasswordRequireDigit) parts.Add("a digit");
        if (s.PasswordRequireSymbol) parts.Add("a symbol");
        return "Use " + string.Join(", ", parts) + ".";
    }
}

/// <summary>
/// Separate token provider for email confirmation so confirmation links can live longer (3 days)
/// than password-reset links (1 hour, the default provider).
/// </summary>
public class EmailConfirmationTokenProvider : DataProtectorTokenProvider<ApplicationUser>
{
    public const string ProviderName = "EmailConfirmation";

    public EmailConfirmationTokenProvider(IDataProtectionProvider dataProtectionProvider,
        IOptions<EmailConfirmationTokenProviderOptions> options, ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
        : base(dataProtectionProvider, options, logger) { }
}

public class EmailConfirmationTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public EmailConfirmationTokenProviderOptions()
    {
        Name = EmailConfirmationTokenProvider.ProviderName;
        TokenLifespan = TimeSpan.FromDays(3);
    }
}
