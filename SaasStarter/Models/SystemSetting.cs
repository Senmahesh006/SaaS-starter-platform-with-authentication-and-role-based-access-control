using System.ComponentModel.DataAnnotations;

namespace SaasStarter.Models;

public class SystemSetting
{
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Key { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Value { get; set; }
}

public static class SettingKeys
{
    public const string CompanyName = "CompanyName";
    public const string LogoUrl = "LogoUrl";
    public const string DefaultRole = "DefaultRole";
    public const string PasswordMinLength = "Password.MinLength";
    public const string PasswordRequireUppercase = "Password.RequireUppercase";
    public const string PasswordRequireLowercase = "Password.RequireLowercase";
    public const string PasswordRequireDigit = "Password.RequireDigit";
    public const string PasswordRequireSymbol = "Password.RequireSymbol";
}
