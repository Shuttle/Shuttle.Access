using Shuttle.Contract;

namespace Shuttle.Access.Query;

public class Identity
{
    public List<string> AlternateNames { get; set; } = [];
    public DateTimeOffset? AuthenticatorRegisteredAt { get; set; }
    public DateTimeOffset? DateActivated { get; set; }
    public DateTimeOffset DateRegistered { get; set; }
    public string Description { get; set; } = string.Empty;
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RegisteredBy { get; set; } = string.Empty;
    public List<Tenant> Tenants { get; set; } = [];
    public List<Role> Roles { get; set; } = [];
    public IdentitySignInMethods SignInMethods { get; set; } = Access.Identity.DefaultSignInMethods;
    public List<ExternalLogin> ExternalLogins { get; set; } = [];

    public class ExternalLogin
    {
        public DateTimeOffset LinkedAt { get; set; }
        public IdentitySignInMethods Method { get; set; }
        public string Provider { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
    }

    public class Specification : Specification<Specification>
    {
        public DateTimeOffset? DateRegisteredStart { get; private set; }
        public string Name { get; private set; } = string.Empty;
        public string NameMatch { get; private set; } = string.Empty;
        public Guid? PermissionId { get; private set; }
        public Guid? RoleId { get; private set; }
        public string RoleName { get; private set; } = string.Empty;
        public bool ShouldIncludeAlternateNames { get; private set; }
        public bool ShouldIncludeExternalLogins { get; private set; }
        public IdentitySignInMethods? SignInMethod { get; private set; }
        public bool ShouldIncludeRoles { get; private set; }
        public Guid? TenantId { get; private set; }
        public bool ShouldIncludePermissions { get; private set; }
        public bool ShouldIncludeTenants { get; private set; }

        public Specification IncludeAlternateNames()
        {
            ShouldIncludeAlternateNames = true;

            return this;
        }

        public Specification IncludeExternalLogins()
        {
            ShouldIncludeExternalLogins = true;

            return this;
        }

        /// <summary>
        ///     Only identities that allow every method in <paramref name="signInMethod" />.
        /// </summary>
        public Specification WithSignInMethod(IdentitySignInMethods signInMethod)
        {
            SignInMethod = signInMethod;

            return this;
        }

        public Specification IncludeRoles()
        {
            ShouldIncludeRoles = true;

            return this;
        }

        public Specification WithDateRegisteredStart(DateTimeOffset date)
        {
            DateRegisteredStart = date;

            return this;
        }

        public Specification WithName(string name)
        {
            Name = name;

            return WithMaximumRows(1);
        }

        public Specification WithNameMatch(string nameMatch)
        {
            NameMatch = Guard.AgainstEmpty(nameMatch);
            return this;
        }

        public Specification WithPermissionId(Guid permissionId)
        {
            PermissionId = permissionId;

            return this;
        }

        public Specification WithRoleId(Guid roleId)
        {
            RoleId = roleId;

            return this;
        }

        public Specification WithRoleName(string roleName)
        {
            RoleName = roleName;

            return this;
        }

        public Specification WithTenantId(Guid tenantId)
        {
            TenantId = Guard.AgainstEmpty(tenantId);

            return this;
        }

        public Specification IncludePermissions()
        {
            ShouldIncludePermissions = true;

            return this;
        }

        public Specification IncludeTenants()
        {
            ShouldIncludeTenants = true;

            return this;
        }
    }
}