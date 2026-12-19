using Shuttle.Contract;

namespace Shuttle.Access.Application;

public enum ExternalIdentityRequestResult
{
    /// <summary>
    ///     No identity is linked to the login, and none is known by its name.  The identity may be registered.
    /// </summary>
    Unknown = 0,

    /// <summary>
    ///     The login belongs to <see cref="ExternalIdentityRequest.IdentityName" />, which may sign in by the method.
    /// </summary>
    Resolved = 1,

    /// <summary>
    ///     The login may not be used: the identity does not allow the method, the name belongs to an identity that is not
    ///     linked to the login (and may not be linked by name), or the identity is linked to another account at the
    ///     provider.
    /// </summary>
    Forbidden = 2
}

/// <summary>
///     Finds the identity that an account at an upstream provider signs in as: by the link to the account's subject
///     identifier, or else by the name the provider reports, when the provider is trusted to link by name, in which case
///     the account is linked as well.
/// </summary>
public class ExternalIdentityRequest
{
    public ExternalIdentityRequest(IdentitySignInMethods method, string provider, string subject, string name, bool linkByName)
    {
        if (!method.IsExternal())
        {
            throw new ArgumentException(string.Format(Access.Resources.ExternalLoginMethodException, method));
        }

        Method = method;
        Provider = Guard.AgainstEmpty(provider);
        Subject = subject ?? string.Empty;
        Name = Guard.AgainstEmpty(name);
        LinkByName = linkByName;
    }

    public bool HasSubject => !string.IsNullOrWhiteSpace(Subject);

    /// <summary>
    ///     The name of the identity that the login resolved to; empty unless <see cref="Result" /> is `Resolved`.
    /// </summary>
    public string IdentityName { get; private set; } = string.Empty;

    public bool LinkByName { get; }
    public IdentitySignInMethods Method { get; }

    /// <summary>
    ///     The name reported by the provider.
    /// </summary>
    public string Name { get; }

    public string Provider { get; }
    public ExternalIdentityRequestResult Result { get; private set; } = ExternalIdentityRequestResult.Unknown;
    public string Subject { get; }

    public ExternalIdentityRequest Forbidden()
    {
        IdentityName = string.Empty;
        Result = ExternalIdentityRequestResult.Forbidden;

        return this;
    }

    public ExternalIdentityRequest Resolved(string identityName)
    {
        IdentityName = Guard.AgainstEmpty(identityName);
        Result = ExternalIdentityRequestResult.Resolved;

        return this;
    }
}
