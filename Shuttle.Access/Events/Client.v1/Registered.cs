namespace Shuttle.Access.Events.Client.v1;

public class Registered
{
    public ClientApplicationType ApplicationType { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public ClientType ClientType { get; set; }
    public ClientConsentType ConsentType { get; set; }
    public string DisplayName { get; set; } = string.Empty;
}
