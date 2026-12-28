namespace Shuttle.Access;

/// <summary>
///     Why access could not wait for the tenant.  The values are persisted, so they may not be changed.
/// </summary>
public enum EmergencyAccessCategory
{
    Security = 1,
    Availability = 2,
    Fault = 3,
    Legal = 4
}
