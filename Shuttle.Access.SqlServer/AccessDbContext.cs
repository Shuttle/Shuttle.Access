using Microsoft.EntityFrameworkCore;

namespace Shuttle.Access.SqlServer;

public class AccessDbContext(DbContextOptions<AccessDbContext> options) : DbContext(options)
{
    public DbSet<Models.Client> Clients { get; set; } = null!;
    public DbSet<Models.Identity> Identities { get; set; } = null!;
    public DbSet<Models.OAuthGrant> OAuthGrants { get; set; } = null!;
    public DbSet<Models.IdentityAlternateName> IdentityAlternateNames { get; set; } = null!;
    public DbSet<Models.IdentityTenant> IdentityTenants { get; set; } = null!;
    public DbSet<Models.IdentityRole> IdentityRoles { get; set; } = null!;
    public DbSet<Models.Permission> Permissions { get; set; } = null!;
    public DbSet<Models.Role> Roles { get; set; } = null!;
    public DbSet<Models.RolePermission> RolePermissions { get; set; } = null!;
    public DbSet<Models.Session> Sessions { get; set; } = null!;
    public DbSet<Models.SessionPermission> SessionPermissions { get; set; } = null!;
    public DbSet<Models.SessionToken> SessionTokens { get; set; } = null!;
    public DbSet<Models.Tenant> Tenants { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Models.Identity>()
            .HasMany(p => p.IdentityAlternateNames)
            .WithOne(f => f.Identity);

        modelBuilder.Entity<Models.Identity>()
            .HasMany(p => p.IdentityRoles)
            .WithOne(f => f.Identity);

        modelBuilder.Entity<Models.Identity>()
            .HasMany(p => p.IdentityTenants)
            .WithOne(f => f.Identity);

        modelBuilder.Entity<Models.IdentityRole>()
            .HasOne(f => f.Role)
            .WithMany()
            .HasForeignKey(f => new { f.TenantId, f.RoleId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id });

        modelBuilder.Entity<Models.IdentityRole>()
            .HasOne(ir => ir.Role)
            .WithMany(r => r.IdentityRoles)
            .HasForeignKey(ir => ir.RoleId)
            .HasPrincipalKey(r => r.Id);

        modelBuilder.Entity<Models.Role>()
            .HasMany(p => p.RolePermissions)
            .WithOne(f => f.Role)
            .HasForeignKey(f => new { f.TenantId, f.RoleId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id });

        modelBuilder.Entity<Models.Session>()
            .Property(p => p.Id).HasDefaultValueSql("NEWID()");

        modelBuilder.Entity<Models.Session>()
            .HasMany(p => p.Permissions)
            .WithOne(f => f.Session);

        modelBuilder.Entity<Models.Session>()
            .HasMany(p => p.Tokens)
            .WithOne(f => f.Session);
    }
}