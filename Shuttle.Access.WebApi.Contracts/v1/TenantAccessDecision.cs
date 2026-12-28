namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     The access may only take place when <see cref="IsAllowed" /> is <c>true</c>.  A denial is also a successful response.
/// </summary>
public class TenantAccessDecision
{
    /// <summary>
    ///     Identifies the entry in the access log, to which the records have to be added.
    /// </summary>
    public Guid LogId { get; set; }

    public bool IsAllowed { get; set; }

    /// <summary>
    ///     1 = Allowed; 2 = Denied; 3 = Allowed without the required grant.
    /// </summary>
    public int Outcome { get; set; }

    public string OutcomeName { get; set; } = string.Empty;
    public Guid? TenantAccessGrantId { get; set; }
}
