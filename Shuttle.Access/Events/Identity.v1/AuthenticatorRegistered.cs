namespace Shuttle.Access.Events.Identity.v1;

public class AuthenticatorRegistered
{
    public string ProtectedSecret { get; set; } = string.Empty;
    public List<string> RecoveryCodeHashes { get; set; } = [];
    public DateTimeOffset RegisteredAt { get; set; }
}
