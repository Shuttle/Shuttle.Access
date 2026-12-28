namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Shuttle.Access, which decides on and logs the access, could not be reached or did not give a usable answer.  There is
///     no access then.
/// </summary>
public class TenantAccessUnavailableException(Exception? innerException = null) : Exception("Access to other tenants is not available at the moment.  Please try again later.", innerException);
