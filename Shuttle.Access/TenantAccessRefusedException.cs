namespace Shuttle.Access;

/// <summary>
///     Whoever is acting may not do so.
/// </summary>
public class TenantAccessRefusedException(string message) : Exception(message);
