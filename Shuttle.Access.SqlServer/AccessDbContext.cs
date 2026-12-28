using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;

namespace Shuttle.Access.SqlServer;

public class AccessDbContext(DbContextOptions<AccessDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<OpenIddictEntityFrameworkCoreApplication<Guid>> ClientApplications { get; set; } = null!;
    public DbSet<OpenIddictEntityFrameworkCoreAuthorization<Guid>> ClientAuthorizations { get; set; } = null!;
    public DbSet<Models.Client> Clients { get; set; } = null!;
    public DbSet<OpenIddictEntityFrameworkCoreScope<Guid>> ClientScopes { get; set; } = null!;
    public DbSet<OpenIddictEntityFrameworkCoreToken<Guid>> ClientTokens { get; set; } = null!;
    /// <summary>
    ///     The ASP.NET Core Data Protection key ring of the authorization server (sign-in cookie, antiforgery tokens),
    ///     shared by every instance of the web API.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    public DbSet<Models.EventSubscription> EventSubscriptions { get; set; } = null!;
    public DbSet<Models.Identity> Identities { get; set; } = null!;
    public DbSet<Models.OAuthGrant> OAuthGrants { get; set; } = null!;
    public DbSet<Models.IdentityAlternateName> IdentityAlternateNames { get; set; } = null!;
    public DbSet<Models.IdentityExternalLogin> IdentityExternalLogins { get; set; } = null!;
    public DbSet<Models.IdentityTenant> IdentityTenants { get; set; } = null!;
    public DbSet<Models.IdentityRole> IdentityRoles { get; set; } = null!;
    public DbSet<Models.Permission> Permissions { get; set; } = null!;
    public DbSet<Models.Role> Roles { get; set; } = null!;
    public DbSet<Models.RolePermission> RolePermissions { get; set; } = null!;
    public DbSet<Models.Session> Sessions { get; set; } = null!;
    public DbSet<Models.SessionPermission> SessionPermissions { get; set; } = null!;
    public DbSet<Models.SessionToken> SessionTokens { get; set; } = null!;
    public DbSet<Models.TenantAccessGrant> TenantAccessGrants { get; set; } = null!;
    public DbSet<Models.TenantAccessLog> TenantAccessLogs { get; set; } = null!;
    public DbSet<Models.TenantAccessScope> TenantAccessScopes { get; set; } = null!;
    public DbSet<Models.Tenant> Tenants { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // the authorization server's (OpenIddict) entities, in the `access` schema
        modelBuilder.UseOpenIddict<Guid>();

        modelBuilder.Entity<OpenIddictEntityFrameworkCoreApplication<Guid>>().ToTable("ClientApplication", "access");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreAuthorization<Guid>>().ToTable("ClientAuthorization", "access");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreScope<Guid>>().ToTable("ClientScope", "access");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreToken<Guid>>().ToTable("ClientToken", "access");

        modelBuilder.Entity<DataProtectionKey>().ToTable("DataProtectionKey", "access");

        modelBuilder.Entity<Models.Identity>()
            .HasMany(p => p.IdentityAlternateNames)
            .WithOne(f => f.Identity);

        modelBuilder.Entity<Models.Identity>()
            .HasMany(p => p.IdentityExternalLogins)
            .WithOne(f => f.Identity);

        modelBuilder.Entity<Models.Identity>()
            .Property(p => p.SignInMethods)
            .HasDefaultValue((int)Identity.DefaultSignInMethods);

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