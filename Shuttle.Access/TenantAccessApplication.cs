using System.Text.RegularExpressions;
using Shuttle.Access.Events.TenantAccessApplication.v1;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     An application to whose data access can be given, and the scopes that it consists of.  It belongs to the identity that
///     registered it, so that no other application can give access to its data.
/// </summary>
public partial class TenantAccessApplication
{
    public const int MaximumScopeNameLength = 200;
    public const int MaximumScopeDescriptionLength = 500;

    private readonly Dictionary<string, TenantAccessScopeRegistration> _scopes = new(StringComparer.Ordinal);

    public string Name { get; private set; } = string.Empty;
    public Guid IdentityId { get; private set; }

    [GeneratedRegex("^(?<application>[a-z0-9][a-z0-9-]*)://[a-z0-9][a-z0-9/-]*$")]
    private static partial Regex ScopeNameExpression();

    public static string Key(string name)
    {
        return $"[tenant-access-application]:name={name}";
    }

    /// <summary>
    ///     Returns the application that the name of a scope starts with, e.g. `broadsheet` for `broadsheet://employees`.
    /// </summary>
    public static string GetName(string scopeName)
    {
        var match = ScopeNameExpression().Match(scopeName ?? string.Empty);

        return match.Success && scopeName!.Length <= MaximumScopeNameLength
            ? match.Groups["application"].Value
            : throw new ArgumentException($"The scope '{scopeName}' has to be in the form 'application://area', in lower case, and may not be longer than {MaximumScopeNameLength} characters.");
    }

    public Registered Register(string name, Guid identityId)
    {
        return On(new Registered
        {
            Name = Guard.AgainstEmpty(name),
            IdentityId = Guard.AgainstEmpty(identityId)
        });
    }

    /// <summary>
    ///     Returns <c>null</c> when the scope has already been registered like this.
    /// </summary>
    public ScopeRegistered? RegisterScope(TenantAccessScopeRegistration scope)
    {
        Guard.AgainstNull(scope);

        if (GetName(scope.Name) != Name)
        {
            throw new ArgumentException($"The scope '{scope.Name}' does not belong to application '{Name}'.");
        }

        var description = (scope.Description ?? string.Empty).Trim();

        if (description.Length is 0 or > MaximumScopeDescriptionLength)
        {
            throw new ArgumentException($"Scope '{scope.Name}' requires a description of no more than {MaximumScopeDescriptionLength} characters.");
        }

        if (_scopes.TryGetValue(scope.Name, out var existing) && existing == scope with { Description = description })
        {
            return null;
        }

        return On(new ScopeRegistered
        {
            Application = Name,
            IdentityId = IdentityId,
            Name = scope.Name,
            Description = description,
            IsWriteAvailable = scope.IsWriteAvailable
        });
    }

    private Registered On(Registered registered)
    {
        Guard.AgainstNull(registered);

        Name = registered.Name;
        IdentityId = registered.IdentityId;

        return registered;
    }

    private ScopeRegistered On(ScopeRegistered scopeRegistered)
    {
        Guard.AgainstNull(scopeRegistered);

        _scopes[scopeRegistered.Name] = new(scopeRegistered.Name, scopeRegistered.Description, scopeRegistered.IsWriteAvailable);

        return scopeRegistered;
    }
}
