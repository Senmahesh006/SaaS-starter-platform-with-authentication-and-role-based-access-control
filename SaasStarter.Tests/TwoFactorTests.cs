using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SaasStarter.Models;

namespace SaasStarter.Tests;

public class TwoFactorTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _factory;
    public TwoFactorTests(AppFactory factory) => _factory = factory;

    [Fact]
    public async Task User_enables_authenticator_and_must_use_it_to_sign_in()
    {
        const string email = "twofa@test.local";
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "Two Factor" };
            Assert.True((await users.CreateAsync(user, BrowserExtensions.Password)).Succeeded);
            await users.AddToRoleAsync(user, Roles.Member);
        }

        var client = await _factory.LoggedInAsync(email);
        var setup = await client.GetStringAsync("/Profile/EnableAuthenticator");
        Assert.Contains("<svg", setup); // QR code rendered
        var key = Regex.Match(setup, "id=\"shared-key\">(?<k>[^<]+)<").Groups["k"].Value.Replace(" ", "").ToUpperInvariant();
        Assert.False(string.IsNullOrEmpty(key));

        var enable = await client.PostFormAsync("/Profile/EnableAuthenticator", "/Profile/EnableAuthenticator",
            new() { ["Code"] = Totp(key) });
        Assert.Contains("/Profile/RecoveryCodes", enable.Headers.Location?.ToString());
        var codesPage = await client.GetStringAsync("/Profile/RecoveryCodes");
        Assert.Contains("Save these codes", codesPage);

        var id = await _factory.UserIdAsync(email);
        Assert.True(await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == id).Select(u => u.TwoFactorEnabled).SingleAsync()));
        Assert.True(await _factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == id && a.Action == AuditActions.TwoFactorEnabled)));

        // Fresh sign-in now needs the second factor.
        var browser = _factory.CreateBrowser();
        var step1 = await browser.LoginAsync(email);
        Assert.Contains("/Identity/Account/LoginWith2fa", step1.Headers.Location?.ToString());
        Assert.True((await browser.GetAsync("/Dashboard")).IsLoginRedirect());

        var bad = await browser.PostFormAsync(step1.Headers.Location!.ToString(), "/Identity/Account/LoginWith2fa?rememberMe=False",
            new() { ["Input.TwoFactorCode"] = "000000" });
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);

        var good = await browser.PostFormAsync(step1.Headers.Location!.ToString(), "/Identity/Account/LoginWith2fa?rememberMe=False",
            new() { ["Input.TwoFactorCode"] = Totp(key) });
        Assert.Contains("/Dashboard", good.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/Dashboard")).StatusCode);

        // Disable again.
        var disable = await browser.PostFormAsync("/Profile/TwoFactor", "/Profile/TwoFactor?handler=Disable", new());
        Assert.Equal(HttpStatusCode.Redirect, disable.StatusCode);
        Assert.False(await _factory.WithDbAsync(db => db.Users.Where(u => u.Id == id).Select(u => u.TwoFactorEnabled).SingleAsync()));
    }

    /// <summary>RFC 6238 TOTP (SHA1, 30s, 6 digits), as used by ASP.NET Core Identity's authenticator provider.</summary>
    private static string Totp(string base32Key)
    {
        var key = Base32Decode(base32Key);
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var output = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in input.TrimEnd('='))
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c);
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }
        return output.ToArray();
    }
}
