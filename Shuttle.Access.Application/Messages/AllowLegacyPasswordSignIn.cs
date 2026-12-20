using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Adds `Password` to the sign-in methods of an identity that was registered before the sign-in methods existed and
///     whose methods have not been set since.  An identity whose methods have been set is left as it is, so that a choice
///     that was made is not undone.
/// </summary>
public class AllowLegacyPasswordSignIn(Guid id, Guid auditTenantId, string auditIdentityName) : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);

    /// <summary>
    ///     Password sign-in was added to the identity's sign-in methods.
    /// </summary>
    public bool Allowed { get; private set; }

    public AllowLegacyPasswordSignIn Allow()
    {
        Allowed = true;

        return this;
    }
}
