namespace SaasStarter.Models;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Member = "Member";

    public static readonly string[] All = { Admin, Manager, Member };
}

public static class Policies
{
    public const string AdminOnly = "AdminOnly";
    public const string ManagerOrAdmin = "ManagerOrAdmin";
    public const string SameTeam = "SameTeam";
}
