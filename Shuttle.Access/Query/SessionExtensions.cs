namespace Shuttle.Access.Query;

public static class SessionExtensions
{
    extension(Session session)
    {
        /// <summary>
        ///     Whether at least one of the permissions has been granted in the tenant.
        /// </summary>
        public bool HasAnyPermission(Guid tenantId, params string[] permissions)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentNullException.ThrowIfNull(permissions);

            return permissions.Any(permission => session.HasPermission(tenantId, permission));
        }

        public bool HasPermission(Guid tenantId, string requiredPermission)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentException.ThrowIfNullOrWhiteSpace(requiredPermission);

            return session.Permissions.Any(permission => permission.TenantId == tenantId && permission.IsSatisfiedBy(requiredPermission));
        }

        public bool HasExpired(TimeSpan sessionRenewalTolerance, string application)
        {
            var token = session.FindSessionToken(application);
            var expiryDate = DateTimeOffset.UtcNow.Subtract(sessionRenewalTolerance);

            return session.ExpiryDate < expiryDate ||
                   (token != null && token.ExpiryDate < expiryDate);
        }

        public Session.SessionToken? FindSessionToken(string application)
        {
            return session.Tokens.FirstOrDefault(item => item.Application.Equals(application, StringComparison.InvariantCultureIgnoreCase));
        }
    }
}