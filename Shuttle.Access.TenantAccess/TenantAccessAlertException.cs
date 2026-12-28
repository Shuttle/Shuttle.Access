namespace Shuttle.Access.TenantAccess;

/// <summary>
///     An alert could not be sent.  Emergency access may not start without it.
/// </summary>
public class TenantAccessAlertException(string message, Exception? innerException = null) : Exception(message, innerException);
