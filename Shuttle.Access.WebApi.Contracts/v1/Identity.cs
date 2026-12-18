namespace Shuttle.Access.WebApi.Contracts.v1;

public class Identity
{
    public List<string> AlternateNames { get; set; } = [];

    /// <summary>
    ///     When the identity's authenticator app (multi-factor authentication) was registered; null without one.
    /// </summary>
    public DateTimeOffset? AuthenticatorRegisteredAt { get; set; }

    public DateTimeOffset? DateActivated { get; set; }
    public DateTimeOffset DateRegistered { get; set; }
    public string Description { get; set; } = string.Empty;
    [Obsolete("A generated password is never persisted; the value is always empty.")]
    public string GeneratedPassword { get; set; } = string.Empty;

    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RegisteredBy { get; set; } = string.Empty;
    public List<Role> Roles { get; set; } = [];
    public List<Tenant> Tenants { get; set; } = [];

    public class Role
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public Guid TenantId { get; set; }
        public string TenantName { get; set; } = string.Empty;
    }

    public class Tenant
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class Specification
    {
        public List<Guid> Ids { get; set; } = [];
        public string Name { get; set; } = string.Empty;
        public string NameMatch { get; set; } = string.Empty;
        public bool ShouldIncludeAlternateNames { get; set; }
        public bool ShouldIncludePermissions { get; set; }
        public bool ShouldIncludeRoles { get; set; }
        public bool ShouldIncludeTenants { get; set; }
    }
}