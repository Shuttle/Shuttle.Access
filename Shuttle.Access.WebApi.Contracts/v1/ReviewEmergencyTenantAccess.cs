namespace Shuttle.Access.WebApi.Contracts.v1;

public class ReviewEmergencyTenantAccess
{
    /// <summary>
    ///     The identity of the person on whose behalf the application is acting.
    /// </summary>
    public Guid IdentityId { get; set; }

    /// <summary>
    ///     1 = Justified; 2 = Not justified.
    /// </summary>
    public int Outcome { get; set; }

    public string Notes { get; set; } = string.Empty;
}
