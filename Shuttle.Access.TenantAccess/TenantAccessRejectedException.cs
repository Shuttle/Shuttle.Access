namespace Shuttle.Access.TenantAccess;

/// <summary>
///     A change to a grant was not accepted; the message explains why, and may be shown to the user.
/// </summary>
public class TenantAccessRejectedException(int statusCode, string message) : Exception(message)
{
    public int StatusCode => statusCode;
}
