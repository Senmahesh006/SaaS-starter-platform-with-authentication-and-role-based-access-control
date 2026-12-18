using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SaasStarter.Models;

namespace SaasStarter.Data;

/// <summary>
/// Main application context. The provider-specific subclasses (<see cref="SqliteDbContext"/> and
/// <see cref="SqlServerDbContext"/>) exist only so each provider keeps its own migrations folder.
/// Application code always depends on ApplicationDbContext.
/// </summary>
public abstract class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    protected ApplicationDbContext(DbContextOptions options) : base(options) { }

    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(b =>
        {
            b.HasOne(u => u.Team)
             .WithMany(t => t.Members)
             .HasForeignKey(u => u.TeamId)
             .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(u => u.IsActive);
        });

        builder.Entity<Team>(b =>
        {
            b.HasIndex(t => t.Name).IsUnique();
            b.HasOne(t => t.Manager)
             .WithMany()
             .HasForeignKey(t => t.ManagerId)
             .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<Invitation>(b =>
        {
            b.HasIndex(i => i.Token).IsUnique();
            b.HasIndex(i => new { i.Email, i.Status });
            b.HasOne(i => i.Team)
             .WithMany()
             .HasForeignKey(i => i.TeamId)
             .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(i => i.InvitedBy)
             .WithMany()
             .HasForeignKey(i => i.InvitedById)
             .OnDelete(DeleteBehavior.NoAction);
            b.Ignore(i => i.EffectiveStatus);
        });

        builder.Entity<Notification>(b =>
        {
            b.HasIndex(n => new { n.UserId, n.IsRead });
            b.HasOne(n => n.User)
             .WithMany()
             .HasForeignKey(n => n.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // AuditLog intentionally has no FK to users: log rows must survive user deletion.
        builder.Entity<AuditLog>(b =>
        {
            b.HasIndex(a => a.Timestamp);
            b.HasIndex(a => new { a.UserId, a.Timestamp });
            b.HasIndex(a => a.Action);
        });

        builder.Entity<SystemSetting>(b => b.HasIndex(s => s.Key).IsUnique());
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAuditLog();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAuditLog();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>The audit log is insert-only.</summary>
    private void GuardAuditLog()
    {
        foreach (var entry in ChangeTracker.Entries<AuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Audit log entries are insert-only and cannot be modified or deleted.");
        }
    }
}

public class SqliteDbContext : ApplicationDbContext
{
    public SqliteDbContext(DbContextOptions<SqliteDbContext> options) : base(options) { }
}

public class SqlServerDbContext : ApplicationDbContext
{
    public SqlServerDbContext(DbContextOptions<SqlServerDbContext> options) : base(options) { }
}
