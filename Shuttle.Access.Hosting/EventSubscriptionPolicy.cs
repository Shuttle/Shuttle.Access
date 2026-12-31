using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Shuttle.Access.Messages.v1;
using Shuttle.Contract;
using Shuttle.Hopper;

namespace Shuttle.Access.Hosting;

public partial class EventSubscriptionPolicy(IOptions<HopperOptions> hopperOptions, IEnumerable<ConfiguredTransport> configuredTransports) : IEventSubscriptionPolicy
{
    private const int MaximumLength = 250;

    private readonly HopperOptions _hopperOptions = Guard.AgainstNull(Guard.AgainstNull(hopperOptions).Value);

    /// <summary>
    ///     Only events, and never a command.  A new event has to be added here deliberately.
    /// </summary>
    public IReadOnlyCollection<string> MessageTypes { get; } = new[]
    {
        typeof(AllSessionsDeleted),
        typeof(SessionDeleted),
        typeof(SessionRefreshed),
        typeof(TenantAccessDeclined),
        typeof(TenantAccessGranted),
        typeof(TenantAccessNotificationReleased),
        typeof(TenantAccessRequested),
        typeof(TenantAccessReviewed),
        typeof(TenantAccessRevoked)
    }.Select(type => type.FullName!).ToList();

    public string GetInboxWorkTransportUri(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) ||
            uri.Length > MaximumLength ||
            UriExpression().Match(uri) is not { Success: true } match)
        {
            throw new ArgumentException("The address of the inbox has to have the form `{scheme}://{transport}/{queue}`.");
        }

        // the scheme and the name of the transport are not case-sensitive in a URI
        var scheme = match.Groups["scheme"].Value.ToLowerInvariant();
        var name = match.Groups["name"].Value.ToLowerInvariant();
        var queue = match.Groups["queue"].Value;

        // the options of a transport return defaults for any other name, so they cannot be used to determine whether there is one
        if (!configuredTransports.Any(item => item.Scheme.Equals(scheme, StringComparison.OrdinalIgnoreCase) && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException($"Shuttle.Access has no transport for '{scheme}://{name}'.");
        }

        // whatever the name of the transport, since more than one may refer to the same broker
        if (GetOwnQueues().Contains(queue, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The queue '{queue}' is used by Shuttle.Access itself.");
        }

        return $"{scheme}://{name}/{queue}";
    }

    private IEnumerable<string> GetOwnQueues()
    {
        return new[]
            {
                _hopperOptions.Inbox.WorkTransportUri?.OriginalString,
                _hopperOptions.Inbox.DeferredTransportUri?.OriginalString,
                _hopperOptions.Inbox.ErrorTransportUri?.OriginalString,
                _hopperOptions.Outbox.WorkTransportUri?.OriginalString,
                _hopperOptions.Outbox.ErrorTransportUri?.OriginalString
            }
            .Concat(_hopperOptions.MessageRoutes.Select(item => item.Uri))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item!.TrimEnd('/').Split('/').Last());
    }

    [GeneratedRegex("^(?<scheme>[a-zA-Z]+)://(?<name>[a-zA-Z0-9._-]+)/(?<queue>[a-zA-Z0-9._-]+)\\z")]
    private static partial Regex UriExpression();
}
