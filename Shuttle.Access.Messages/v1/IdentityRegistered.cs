namespace Shuttle.Access.Messages.v1;

public class IdentityRegistered
{
    public bool Activated { get; set; }
    [Obsolete("A generated password is never persisted or published; the value is ignored.")]
    public string GeneratedPassword { get; set; } = string.Empty;
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RegisteredBy { get; set; } = string.Empty;
}