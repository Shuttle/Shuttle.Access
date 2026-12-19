using System.Security.Cryptography;
using System.Text;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     An account at an upstream provider (an OAuth provider name, or the URI of an OpenID Connect issuer) that is linked
///     to an identity, by the provider's stable subject identifier rather than by the name it reports.
/// </summary>
public record IdentityExternalLogin
{
    public IdentityExternalLogin(IdentitySignInMethods method, string provider, string subject)
    {
        if (!method.IsExternal())
        {
            throw new ArgumentException(string.Format(Resources.ExternalLoginMethodException, method));
        }

        Method = method;
        Provider = Guard.AgainstEmpty(provider);
        Subject = Guard.AgainstEmpty(subject);
    }

    public IdentitySignInMethods Method { get; }
    public string Provider { get; }
    public string Subject { get; }

    public bool IsProvider(IdentitySignInMethods method, string provider)
    {
        return Method == method && Provider.Equals(provider, StringComparison.OrdinalIgnoreCase);
    }

    public bool Matches(IdentitySignInMethods method, string provider, string subject)
    {
        return IsProvider(method, provider) && Subject.Equals(subject, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The unique key of the login: hashed, since a provider (issuer URI) and subject may exceed the key's length.
    /// </summary>
    public string Key()
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{Provider.ToLowerInvariant()}\n{Subject}"));

        return $"[identity]:external-login={Method}/{Convert.ToHexString(hash)}";
    }
}
