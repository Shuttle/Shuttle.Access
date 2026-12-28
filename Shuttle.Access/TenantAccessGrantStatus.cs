namespace Shuttle.Access;

public enum TenantAccessGrantStatus
{
    /// <summary>
    ///     Waiting for a decision; there is no access yet.
    /// </summary>
    Requested = 1,

    /// <summary>
    ///     The request was not decided on in time, and can no longer be approved.
    /// </summary>
    Lapsed = 2,
    Declined = 3,
    Active = 4,
    Expired = 5,
    Revoked = 6
}
