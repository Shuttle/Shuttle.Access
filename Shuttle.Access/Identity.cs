using Shuttle.Access.Events.Identity.v1;
using Shuttle.Contract;

namespace Shuttle.Access;

public enum IdentityAlternateNamePromotionMode
{
    Replace = 1,
    Swap = 2
}

public class Identity
{
    private readonly List<Guid> _tenantIds = [];
    private readonly List<Guid> _roleIds = [];
    private readonly List<string> _alternateNames = [];
    private readonly List<string> _recoveryCodeHashes = [];
    private readonly List<IdentityExternalLogin> _externalLogins = [];
    private byte[]? _passwordHash;
    public bool Activated => DateActivated.HasValue;

    /// <summary>
    ///     The sign-in methods of an identity that is registered without any (or before the methods existed): everything
    ///     but `Password`, which has to be allowed explicitly.
    /// </summary>
    public const IdentitySignInMethods DefaultSignInMethods = IdentitySignInMethods.OAuth | IdentitySignInMethods.OpenId;

    /// <summary>
    ///     The ways in which the identity may sign in.  An identity registered without any (or before the value existed)
    ///     allows <see cref="DefaultSignInMethods" />.
    /// </summary>
    public IdentitySignInMethods SignInMethods { get; private set; } = DefaultSignInMethods;

    /// <summary>
    ///     The identity was registered before the sign-in methods existed and they have not been set since, so that its
    ///     <see cref="SignInMethods" /> are the <see cref="DefaultSignInMethods" /> rather than a choice that was made.
    /// </summary>
    public bool HasLegacySignInMethods { get; private set; }

    public IReadOnlyList<IdentityExternalLogin> ExternalLogins => _externalLogins.AsReadOnly();

    /// <summary>
    ///     The encrypted shared secret of the identity's authenticator app (see <see cref="IAuthenticatorSecretProtector" />).
    /// </summary>
    public string AuthenticatorProtectedSecret { get; private set; } = string.Empty;

    public DateTimeOffset? AuthenticatorRegisteredAt { get; private set; }
    public bool HasAuthenticator => AuthenticatorRegisteredAt.HasValue;
    public long LastAuthenticatorTimeStep { get; private set; }
    public int RecoveryCodesRemaining => _recoveryCodeHashes.Count;
    public IReadOnlyList<string> AlternateNames => _alternateNames.AsReadOnly();
    public DateTimeOffset? DateActivated { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public bool HasPasswordResetToken => PasswordResetToken.HasValue;

    public string Name { get; private set; } = string.Empty;
    public Guid? PasswordResetToken { get; private set; }
    public bool Removed { get; private set; }

    public Activated Activate(DateTimeOffset dateActivated)
    {
        return On(new Activated
        {
            DateActivated = dateActivated
        });
    }

    public AlternateNameAdded AddAlternateName(string name)
    {
        Guard.AgainstEmpty(name);

        return IsKnownAs(name)
            ? throw new ApplicationException(string.Format(Resources.DuplicateIdentityAlternateNameException, Name, name))
            : On(new AlternateNameAdded { Name = name });
    }

    public bool IsKnownAs(string name)
    {
        return Name.Equals(name) || _alternateNames.Contains(name);
    }

    public AlternateNameRemoved RemoveAlternateName(string name)
    {
        return !_alternateNames.Contains(name)
            ? throw new InvalidOperationException(string.Format(Resources.IdentityAlternateNameNotFoundException, name, Name))
            : On(new AlternateNameRemoved { Name = name });
    }

    public RoleAdded AddRole(Guid roleId)
    {
        return IsInRole(roleId) 
            ? throw new ApplicationException(string.Format(Resources.DuplicateIdentityRoleException, Name, roleId)) 
            : On(new RoleAdded { RoleId = roleId });
    }

    public bool IsInRole(Guid roleId)
    {
        return _roleIds.Contains(roleId);
    }

    public TenantAdded AddTenant(Guid tenantId)
    {
        return IsInTenant(tenantId) 
            ? throw new ApplicationException(string.Format(Resources.DuplicateIdentityTenantException, Name, tenantId)) 
            : On(new TenantAdded { TenantId = tenantId });
    }

    public bool IsInTenant(Guid tenantId)
    {
        return _tenantIds.Contains(tenantId);
    }

    public static string Key(string name)
    {
        return $"[identity]:name={name}";
    }

    private PasswordResetTokenRegistered On(PasswordResetTokenRegistered passwordResetTokenRegistered)
    {
        Guard.AgainstNull(passwordResetTokenRegistered);

        PasswordResetToken = passwordResetTokenRegistered.Token;

        return passwordResetTokenRegistered;
    }

    private Registered On(Registered registered)
    {
        Guard.AgainstNull(registered);

        Name = registered.Name;
        Description = registered.Description;
        _passwordHash = registered.PasswordHash;
        SignInMethods = registered.SignInMethods ?? DefaultSignInMethods;
        HasLegacySignInMethods = !registered.SignInMethods.HasValue;

        Removed = false;

        return registered;
    }

    private Activated On(Activated activated)
    {
        Guard.AgainstNull(activated);

        DateActivated = activated.DateActivated;

        return activated;
    }

    private PasswordSet On(PasswordSet passwordSet)
    {
        Guard.AgainstNull(passwordSet);

        _passwordHash = passwordSet.PasswordHash;
        PasswordResetToken = null;

        return passwordSet;
    }

    private NameSet On(NameSet nameSet)
    {
        Guard.AgainstNull(nameSet);

        Name = nameSet.Name;

        return nameSet;
    }

    private DescriptionSet On(DescriptionSet descriptionSet)
    {
        Guard.AgainstNull(descriptionSet);

        Description = descriptionSet.Description;

        return descriptionSet;
    }

    private AlternateNameAdded On(AlternateNameAdded alternateNameAdded)
    {
        Guard.AgainstNull(alternateNameAdded);

        _alternateNames.Add(alternateNameAdded.Name);

        return alternateNameAdded;
    }

    private AlternateNameRemoved On(AlternateNameRemoved alternateNameRemoved)
    {
        Guard.AgainstNull(alternateNameRemoved);

        _alternateNames.Remove(alternateNameRemoved.Name);

        return alternateNameRemoved;
    }

    private RoleAdded On(RoleAdded roleAdded)
    {
        Guard.AgainstNull(roleAdded);

        _roleIds.Add(roleAdded.RoleId);

        return roleAdded;
    }

    private TenantAdded On(TenantAdded tenantAdded)
    {
        Guard.AgainstNull(tenantAdded);

        _tenantIds.Add(tenantAdded.TenantId);

        return tenantAdded;
    }

    private RoleRemoved On(RoleRemoved roleRemoved)
    {
        Guard.AgainstNull(roleRemoved);

        _roleIds.Remove(roleRemoved.RoleId);

        return roleRemoved;
    }

    private TenantRemoved On(TenantRemoved tenantRemoved)
    {
        Guard.AgainstNull(tenantRemoved);

        _tenantIds.Remove(tenantRemoved.TenantId);

        return tenantRemoved;
    }

    private Removed On(Removed removed)
    {
        Guard.AgainstNull(removed);

        Removed = true;

        return removed;
    }

    public bool HasPassword => _passwordHash is { Length: > 0 };

    public bool HasRecoveryCode(string recoveryCodeHash)
    {
        return _recoveryCodeHashes.Contains(recoveryCodeHash, StringComparer.OrdinalIgnoreCase);
    }

    public AuthenticatorRegistered RegisterAuthenticator(string protectedSecret, IEnumerable<string> recoveryCodeHashes, DateTimeOffset registeredAt)
    {
        Guard.AgainstEmpty(protectedSecret);

        // the authenticator is the second factor of the password sign-in; an upstream provider applies its own
        GuardPasswordSignIn();

        if (HasAuthenticator)
        {
            throw new DomainException(string.Format(Resources.AuthenticatorAlreadyRegisteredException, Name));
        }

        return On(new AuthenticatorRegistered
        {
            ProtectedSecret = protectedSecret,
            RecoveryCodeHashes = GuardRecoveryCodeHashes(recoveryCodeHashes),
            RegisteredAt = registeredAt
        });
    }

    public RecoveryCodesRegistered RegisterRecoveryCodes(IEnumerable<string> recoveryCodeHashes)
    {
        GuardAuthenticator();

        return On(new RecoveryCodesRegistered
        {
            RecoveryCodeHashes = GuardRecoveryCodeHashes(recoveryCodeHashes)
        });
    }

    public AuthenticatorRemoved RemoveAuthenticator(DateTimeOffset removedAt)
    {
        GuardAuthenticator();

        return On(new AuthenticatorRemoved
        {
            RemovedAt = removedAt
        });
    }

    public AuthenticatorUsed UseAuthenticator(long timeStep)
    {
        GuardAuthenticator();

        // a code is accepted only once (RFC 6238, section 5.2)
        if (timeStep <= LastAuthenticatorTimeStep)
        {
            throw new DomainException(Resources.AuthenticatorCodeUsedException);
        }

        return On(new AuthenticatorUsed
        {
            TimeStep = timeStep
        });
    }

    public RecoveryCodeUsed UseRecoveryCode(string recoveryCodeHash)
    {
        GuardAuthenticator();

        if (!HasRecoveryCode(recoveryCodeHash))
        {
            throw new DomainException(Resources.RecoveryCodeUnknownException);
        }

        return On(new RecoveryCodeUsed
        {
            RecoveryCodeHash = recoveryCodeHash
        });
    }

    private void GuardAuthenticator()
    {
        if (!HasAuthenticator)
        {
            throw new DomainException(string.Format(Resources.AuthenticatorNotRegisteredException, Name));
        }
    }

    private static List<string> GuardRecoveryCodeHashes(IEnumerable<string> recoveryCodeHashes)
    {
        var result = Guard.AgainstNull(recoveryCodeHashes).ToList();

        return result.Count == 0 || result.Any(string.IsNullOrWhiteSpace)
            ? throw new ArgumentException(Resources.RecoveryCodeHashesException)
            : result;
    }

    private AuthenticatorRegistered On(AuthenticatorRegistered authenticatorRegistered)
    {
        Guard.AgainstNull(authenticatorRegistered);

        AuthenticatorProtectedSecret = authenticatorRegistered.ProtectedSecret;
        AuthenticatorRegisteredAt = authenticatorRegistered.RegisteredAt;
        LastAuthenticatorTimeStep = 0;

        _recoveryCodeHashes.Clear();
        _recoveryCodeHashes.AddRange(authenticatorRegistered.RecoveryCodeHashes);

        return authenticatorRegistered;
    }

    private AuthenticatorRemoved On(AuthenticatorRemoved authenticatorRemoved)
    {
        Guard.AgainstNull(authenticatorRemoved);

        AuthenticatorProtectedSecret = string.Empty;
        AuthenticatorRegisteredAt = null;

        _recoveryCodeHashes.Clear();

        return authenticatorRemoved;
    }

    private AuthenticatorUsed On(AuthenticatorUsed authenticatorUsed)
    {
        Guard.AgainstNull(authenticatorUsed);

        LastAuthenticatorTimeStep = authenticatorUsed.TimeStep;

        return authenticatorUsed;
    }

    private RecoveryCodesRegistered On(RecoveryCodesRegistered recoveryCodesRegistered)
    {
        Guard.AgainstNull(recoveryCodesRegistered);

        _recoveryCodeHashes.Clear();
        _recoveryCodeHashes.AddRange(recoveryCodesRegistered.RecoveryCodeHashes);

        return recoveryCodesRegistered;
    }

    private RecoveryCodeUsed On(RecoveryCodeUsed recoveryCodeUsed)
    {
        Guard.AgainstNull(recoveryCodeUsed);

        _recoveryCodeHashes.RemoveAll(item => item.Equals(recoveryCodeUsed.RecoveryCodeHash, StringComparison.OrdinalIgnoreCase));

        return recoveryCodeUsed;
    }

    public PasswordVerificationResult VerifyPassword(IHashingService hashingService, string password)
    {
        Guard.AgainstNull(hashingService);

        return HasPassword
            ? hashingService.VerifyPassword(_passwordHash!, password)
            : PasswordVerificationResult.Failed;
    }

    public Registered Register(string name, string description, byte[] passwordHash, string registeredBy, bool activated, IdentitySignInMethods signInMethods = DefaultSignInMethods)
    {
        GuardSignInMethods(signInMethods);

        if (passwordHash is { Length: > 0 } && !signInMethods.Allows(IdentitySignInMethods.Password))
        {
            throw new DomainException(string.Format(Resources.PasswordSignInNotAllowedException, name));
        }

        return On(new Registered
        {
            Name = name,
            Description = description,
            PasswordHash = passwordHash,
            RegisteredBy = registeredBy,
            DateRegistered = DateTimeOffset.UtcNow,
            Activated = activated,
            SignInMethods = signInMethods
        });
    }

    public bool AllowsSignInMethod(IdentitySignInMethods method)
    {
        return SignInMethods.Allows(method);
    }

    public bool HasExternalLogin(IdentitySignInMethods method, string provider, string subject)
    {
        return _externalLogins.Any(item => item.Matches(method, provider, subject));
    }

    /// <summary>
    ///     Whether an account at the provider other than <paramref name="subject" /> is linked already.
    /// </summary>
    public bool HasOtherExternalLogin(IdentitySignInMethods method, string provider, string subject)
    {
        return _externalLogins.Any(item => item.IsProvider(method, provider) && !item.Subject.Equals(subject, StringComparison.Ordinal));
    }

    public ExternalLoginLinked LinkExternalLogin(IdentitySignInMethods method, string provider, string subject, DateTimeOffset linkedAt)
    {
        var externalLogin = new IdentityExternalLogin(method, provider, subject);

        if (HasExternalLogin(method, provider, subject))
        {
            throw new DomainException(string.Format(Resources.ExternalLoginAlreadyLinkedException, provider, Name));
        }

        if (HasOtherExternalLogin(method, provider, subject))
        {
            throw new DomainException(string.Format(Resources.ExternalLoginProviderAlreadyLinkedException, Name, provider));
        }

        return On(new ExternalLoginLinked
        {
            Method = externalLogin.Method,
            Provider = externalLogin.Provider,
            Subject = externalLogin.Subject,
            LinkedAt = linkedAt
        });
    }

    public ExternalLoginUnlinked UnlinkExternalLogin(IdentitySignInMethods method, string provider, string subject)
    {
        return !HasExternalLogin(method, provider, subject)
            ? throw new InvalidOperationException(string.Format(Resources.ExternalLoginNotFoundException, provider, Name))
            : On(new ExternalLoginUnlinked
            {
                Method = method,
                Provider = provider,
                Subject = subject
            });
    }

    public PasswordRemoved RemovePassword(DateTimeOffset removedAt)
    {
        if (!HasPassword)
        {
            throw new DomainException(string.Format(Resources.PasswordNotSetException, Name));
        }

        return On(new PasswordRemoved
        {
            RemovedAt = removedAt
        });
    }

    /// <summary>
    ///     Sets the ways in which the identity may sign in.  Without `Password` the identity's authenticator is removed and
    ///     its password cleared as well, so the returned events are to be added to the stream in order.
    /// </summary>
    public IEnumerable<object> SetSignInMethods(IdentitySignInMethods signInMethods, DateTimeOffset at)
    {
        GuardSignInMethods(signInMethods);

        if (signInMethods == SignInMethods)
        {
            throw new DomainException(string.Format(Resources.PropertyUnchangedException, nameof(SignInMethods), SignInMethods));
        }

        var result = new List<object>();

        if (!signInMethods.Allows(IdentitySignInMethods.Password))
        {
            if (HasAuthenticator)
            {
                result.Add(RemoveAuthenticator(at));
            }

            if (HasPassword)
            {
                result.Add(RemovePassword(at));
            }
        }

        result.Add(On(new SignInMethodsSet
        {
            SignInMethods = signInMethods
        }));

        return result;
    }

    private void GuardPasswordSignIn()
    {
        if (!AllowsSignInMethod(IdentitySignInMethods.Password))
        {
            throw new DomainException(string.Format(Resources.PasswordSignInNotAllowedException, Name));
        }
    }

    private static void GuardSignInMethods(IdentitySignInMethods signInMethods)
    {
        if (!signInMethods.IsValid())
        {
            throw new DomainException(string.Format(Resources.SignInMethodsInvalidException, signInMethods));
        }
    }

    private ExternalLoginLinked On(ExternalLoginLinked externalLoginLinked)
    {
        Guard.AgainstNull(externalLoginLinked);

        _externalLogins.Add(new(externalLoginLinked.Method, externalLoginLinked.Provider, externalLoginLinked.Subject));

        return externalLoginLinked;
    }

    private ExternalLoginUnlinked On(ExternalLoginUnlinked externalLoginUnlinked)
    {
        Guard.AgainstNull(externalLoginUnlinked);

        _externalLogins.RemoveAll(item => item.Matches(externalLoginUnlinked.Method, externalLoginUnlinked.Provider, externalLoginUnlinked.Subject));

        return externalLoginUnlinked;
    }

    private PasswordRemoved On(PasswordRemoved passwordRemoved)
    {
        Guard.AgainstNull(passwordRemoved);

        _passwordHash = null;
        PasswordResetToken = null;

        return passwordRemoved;
    }

    private SignInMethodsSet On(SignInMethodsSet signInMethodsSet)
    {
        Guard.AgainstNull(signInMethodsSet);

        SignInMethods = signInMethodsSet.SignInMethods;
        HasLegacySignInMethods = false;

        return signInMethodsSet;
    }

    public PasswordResetTokenRegistered RegisterPasswordResetToken()
    {
        GuardPasswordSignIn();

        if (HasPasswordResetToken)
        {
            throw new DomainException(Resources.RegisterPasswordResetTokenException);
        }

        return On(new PasswordResetTokenRegistered
        {
            Token = Guid.NewGuid()
        });
    }

    public Removed Remove()
    {
        return On(new Removed());
    }

    public RoleRemoved RemoveRole(Guid roleId)
    {
        return !IsInRole(roleId) 
            ? throw new InvalidOperationException(string.Format(Resources.IdentityRoleNotFoundException, roleId, Name)) 
            : On(new RoleRemoved { RoleId = roleId });
    }

    public TenantRemoved RemoveTenant(Guid tenantId)
    {
        return !IsInTenant(tenantId) 
            ? throw new InvalidOperationException(string.Format(Resources.IdentityTenantNotFoundException, tenantId, Name)) 
            : On(new TenantRemoved { TenantId = tenantId });
    }

    public DescriptionSet SetDescription(string description)
    {
        if (description.Equals(Description))
        {
            throw new DomainException(string.Format(Resources.PropertyUnchangedException, "Description", Description));
        }

        return On(new DescriptionSet
        {
            Description = description
        });
    }

    public NameSet SetName(string name)
    {
        if (name.Equals(Name))
        {
            throw new DomainException(string.Format(Resources.PropertyUnchangedException, "Name", Name));
        }

        return On(new NameSet
        {
            Name = name
        });
    }

    public PasswordSet SetPassword(byte[] passwordHash)
    {
        Guard.AgainstNull(passwordHash);

        if (passwordHash.Length == 0)
        {
            throw new ArgumentException(Resources.PasswordHashException);
        }

        GuardPasswordSignIn();

        return On(new PasswordSet
        {
            PasswordHash = passwordHash
        });
    }
}