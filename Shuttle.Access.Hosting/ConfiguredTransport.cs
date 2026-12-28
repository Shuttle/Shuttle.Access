namespace Shuttle.Access.Hosting;

/// <summary>
///     A transport that has been configured.  The options of a transport return defaults for any other name, so they cannot be
///     used to determine whether there is one.
/// </summary>
public record ConfiguredTransport(string Scheme, string Name);
