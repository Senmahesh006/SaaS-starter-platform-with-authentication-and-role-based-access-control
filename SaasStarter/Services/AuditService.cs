using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Data;
using SaasStarter.Models;

namespace SaasStarter.Services;

public interface IAuditService
{
    /// <summary>Writes an audit entry. The acting user defaults to the signed-in user.</summary>
    Task LogAsync(string action, string? entity = null, string? entityId = null, string? details = null, string? userId = null);
}

public class AuditService : IAuditService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpContextAccessor _http;
    private readonly ILogger<AuditService> _logger;

    public AuditService(IServiceScopeFactory scopeFactory, IHttpContextAccessor http, ILogger<AuditService> logger)
    {
        _scopeFactory = scopeFactory;
        _http = http;
        _logger = logger;
    }

    public async Task LogAsync(string action, string? entity = null, string? entityId = null, string? details = null, string? userId = null)
    {
        var context = _http.HttpContext;
        userId ??= context?.User.FindFirstValue(ClaimTypes.NameIdentifier);

        var entry = new AuditLog
        {
            UserId = userId,
            Action = action,
            Entity = entity,
            EntityId = entityId,
            Details = details is { Length: > 1000 } ? details[..1000] : details,
            IpAddress = ClientInfo.GetIpAddress(context),
            Timestamp = DateTime.UtcNow
        };

        try
        {
            // A separate context keeps audit writes independent of the caller's unit of work.
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.AuditLogs.Add(entry);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write audit entry {Action} for user {UserId}.", action, userId);
        }
    }
}

public static class AuditQueryExtensions
{
    public static IQueryable<AuditLog> ForUsers(this IQueryable<AuditLog> query, IEnumerable<string> userIds)
    {
        var ids = userIds.ToList();
        return query.Where(a => a.UserId != null && ids.Contains(a.UserId));
    }

    public static Task<List<AuditLog>> RecentAsync(this IQueryable<AuditLog> query, int count) =>
        query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id).Take(count).ToListAsync();
}
