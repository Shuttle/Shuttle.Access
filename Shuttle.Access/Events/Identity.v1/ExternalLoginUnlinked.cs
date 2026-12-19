namespace Shuttle.Access.Events.Identity.v1;

public class ExternalLoginUnlinked
{
    public IdentitySignInMethods Method { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
}
