namespace Shuttle.Access.Events.Identity.v1;

public class AuthenticatorUsed
{
    /// <summary>
    ///     The TOTP time step of the accepted code; a code of the same or an earlier time step is never accepted again.
    /// </summary>
    public long TimeStep { get; set; }
}
