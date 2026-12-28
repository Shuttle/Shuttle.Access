namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     Someone who belongs to the system tenant asks for access that cannot wait for the tenant.
/// </summary>
public class RequestEmergencyTenantAccess : GrantTenantAccess
{
    /// <summary>
    ///     1 = Security; 2 = Availability; 3 = Fault; 4 = Legal.
    /// </summary>
    public int Category { get; set; }

    /// <summary>
    ///     Only when the law prohibits that the tenant is notified.
    /// </summary>
    public string? LegalBasis { get; set; }

    public string? LegalBasisConfirmedBy { get; set; }
}
