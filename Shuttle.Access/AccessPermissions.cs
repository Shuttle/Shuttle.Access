namespace Shuttle.Access;

public static class AccessPermissions
{
    public const string Administrator = "access://*";

    public static class Clients
    {
        public const string Manage = "access://clients/manage";
        public const string Register = "access://clients/register";
        public const string View = "access://clients/view";
    }

    public static class Identities
    {
        public const string Activate = "access://identities/activate";
        public const string Manage = "access://identities/manage";
        public const string Register = "access://identities/register";
        public const string Remove = "access://identities/remove";
        public const string View = "access://identities/view";
    }

    public static class IdentityTenants
    {
        public const string Manage = "access://identity-tenants/manage";
        public const string Remove = "access://identity-tenants/remove";
        public const string View = "access://identity-tenants/view";
    }

    public static class Permissions
    {
        public const string Manage = "access://permissions/manage";
        public const string Register = "access://permissions/register";
        public const string View = "access://permissions/view";
    }

    public static class Roles
    {
        public const string View = "access://roles/view";
        public const string Manage = "access://roles/manage";
        public const string Register = "access://roles/register";
        public const string Remove = "access://roles/remove";
    }

    public static class Sessions
    {
        public const string Manage = "access://sessions/manage";
        public const string Register = "access://sessions/register";
        public const string View = "access://sessions/view";
    }

    public static class Subscriptions
    {
        public const string Manage = "access://subscriptions/manage";

        /// <summary>
        ///     For a trusted application that has the events of Shuttle.Access sent to its own inbox.
        /// </summary>
        public const string Register = "access://subscriptions/register";
        public const string View = "access://subscriptions/view";
    }

    public static class TenantAccessGrants
    {
        /// <summary>
        ///     For an application that acts on behalf of others, and only for the scopes that it has registered itself.
        /// </summary>
        public const string Delegate = "access://tenant-access-grants/delegate";
        public const string Manage = "access://tenant-access-grants/manage";
        public const string View = "access://tenant-access-grants/view";
    }

    public static class Tenants
    {
        public const string Manage = "access://tenants/manage";
        public const string Register = "access://tenants/register";
        public const string View = "access://tenants/view";
    }
}