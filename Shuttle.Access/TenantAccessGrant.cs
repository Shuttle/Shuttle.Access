using Shuttle.Access.Events.TenantAccessGrant.v1;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     Access to the data of a tenant in one application, for a specific ticket.  A grant cannot be extended or changed: a new
///     one is given instead, so that each decision is recorded.
///     An invalid value results in an <see cref="ArgumentException" />, and a change that the current state does not allow in a
///     <see cref="DomainException" />.
/// </summary>
public class TenantAccessGrant
{
    public const int MaximumTicketReferenceLength = 100;
    public const int MaximumReasonLength = 500;
    public const int MaximumLegalBasisLength = 500;
    public const int MaximumNameLength = 320;
    public const int MaximumReviewNotesLength = 1000;

    private int _reviewWorkingDays;

    public Guid TenantId { get; private set; }
    public TenantAccessGrantType Type { get; private set; }
    public string Application { get; private set; } = string.Empty;
    public string TicketReference { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public IReadOnlyCollection<string> Scopes { get; private set; } = [];
    public bool IsWriteAllowed { get; private set; }
    public int DurationHours { get; private set; }
    public DateTimeOffset? RequestedAt { get; private set; }
    public TenantAccessActor? RequestedBy { get; private set; }
    public DateTimeOffset? LapsesAt { get; private set; }
    public DateTimeOffset? GrantedAt { get; private set; }
    public TenantAccessActor? GrantedBy { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? DeclinedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public EmergencyAccessCategory? Category { get; private set; }
    public bool IsUnapproved { get; private set; }
    public string LegalBasis { get; private set; } = string.Empty;
    public string LegalBasisConfirmedBy { get; private set; } = string.Empty;
    public DateTimeOffset? NotificationReleasedAt { get; private set; }
    public DateTimeOffset? ReviewDueAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public DateTimeOffset? ReviewAlertedAt { get; private set; }

    /// <summary>
    ///     The tenant may not be told, or be shown, that there was any access.
    /// </summary>
    public bool IsNotificationWithheld => LegalBasis.Length > 0 && !NotificationReleasedAt.HasValue;

    /// <summary>
    ///     Emergency access that did not take place, or that the tenant may not be told about, is not visible to the tenant.
    /// </summary>
    public bool IsVisibleToTenant => Type != TenantAccessGrantType.Emergency || (GrantedAt.HasValue && !IsNotificationWithheld);

    /// <summary>
    ///     Asks for access.  This gives no access until someone who belongs to the tenant approves it.
    /// </summary>
    public Requested Request(Guid tenantId, string ticketReference, string reason, IEnumerable<string> scopes, bool isWriteAllowed, int durationHours, TenantAccessOptions options, DateTimeOffset now, TenantAccessActor requestedBy)
    {
        return Request(TenantAccessGrantType.Tenant, tenantId, null, ticketReference, reason, scopes, isWriteAllowed, durationHours, string.Empty, string.Empty, options, now, requestedBy);
    }

    /// <summary>
    ///     Asks for access that cannot wait for the tenant.  Someone else in the system tenant has to approve it, or see
    ///     <see cref="Activate" />.
    /// </summary>
    public Requested RequestEmergency(Guid tenantId, EmergencyAccessCategory category, string ticketReference, string reason, IEnumerable<string> scopes, bool isWriteAllowed, int durationHours, string? legalBasis, string? legalBasisConfirmedBy, TenantAccessOptions options, DateTimeOffset now, TenantAccessActor requestedBy)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentException("A category is required.");
        }

        var isNotificationWithheld = !string.IsNullOrWhiteSpace(legalBasis) || !string.IsNullOrWhiteSpace(legalBasisConfirmedBy);

        return Request(TenantAccessGrantType.Emergency, tenantId, category, ticketReference, reason, scopes, isWriteAllowed, durationHours,
            isNotificationWithheld ? GetText(legalBasis, MaximumLegalBasisLength, "legal basis for not notifying the tenant") : string.Empty,
            isNotificationWithheld ? GetText(legalBasisConfirmedBy, MaximumNameLength, "name of the person who confirmed the legal basis") : string.Empty,
            options, now, requestedBy);
    }

    /// <summary>
    ///     Someone who belongs to the tenant gives access without a request.
    /// </summary>
    public Granted Grant(Guid tenantId, string ticketReference, string reason, IEnumerable<string> scopes, bool isWriteAllowed, int durationHours, TenantAccessOptions options, DateTimeOffset now, TenantAccessActor grantedBy)
    {
        GuardAgainstExisting();

        var grantedScopes = GetScopes(scopes);

        return On(GetGranted(Guard.AgainstEmpty(tenantId), TenantAccessGrantType.Tenant, GetText(ticketReference, MaximumTicketReferenceLength, "ticket reference"), GetText(reason, MaximumReasonLength, "reason"), grantedScopes, isWriteAllowed, GetDurationHours(options, TenantAccessGrantType.Tenant, durationHours), options, now, grantedBy, false));
    }

    /// <summary>
    ///     The access may be less than what was requested, but never more: that requires a new request.
    /// </summary>
    public Granted Approve(IEnumerable<string> scopes, bool isWriteAllowed, int durationHours, TenantAccessOptions options, DateTimeOffset now, TenantAccessActor grantedBy)
    {
        GuardAgainstDecided(now);

        if (Type == TenantAccessGrantType.Emergency && IsSame(grantedBy, RequestedBy))
        {
            throw new DomainException("Emergency access has to be approved by someone other than the person who requested it.");
        }

        var grantedScopes = GetScopes(scopes);

        if (grantedScopes.Except(Scopes).Any())
        {
            throw new DomainException("The scopes may not include any that were not requested.");
        }

        if (isWriteAllowed && !IsWriteAllowed)
        {
            throw new DomainException("Write access was not requested.");
        }

        if (GetDurationHours(options, Type, durationHours) > DurationHours)
        {
            throw new DomainException("The duration may not be longer than was requested.");
        }

        return On(GetGranted(TenantId, Type, TicketReference, Reason, grantedScopes, isWriteAllowed, durationHours, options, now, grantedBy, false));
    }

    /// <summary>
    ///     Whoever requested emergency access starts it, for a short time, when nobody else is available to approve it.
    /// </summary>
    public Granted Activate(TenantAccessOptions options, DateTimeOffset now, TenantAccessActor activatedBy)
    {
        GuardAgainstOtherType();
        GuardAgainstDecided(now);

        if (!IsSame(activatedBy, RequestedBy))
        {
            throw new DomainException("Emergency access can only be started without approval by the person who requested it.");
        }

        return On(GetGranted(TenantId, Type, TicketReference, Reason, Scopes.ToList(), IsWriteAllowed, Math.Min(Guard.AgainstNull(options).UnapprovedDurationHours, DurationHours), options, now, activatedBy, true));
    }

    public Declined Decline(DateTimeOffset now, TenantAccessActor declinedBy)
    {
        GuardAgainstDecided(now);
        Guard.AgainstNull(declinedBy);

        return On(new Declined
        {
            DeclinedAt = now,
            DeclinedByIdentityId = declinedBy.IdentityId,
            DeclinedBy = declinedBy.IdentityName
        });
    }

    /// <summary>
    ///     Returns <c>null</c> when the grant has already been revoked, so that it is safe to retry.
    /// </summary>
    public Revoked? Revoke(DateTimeOffset now, TenantAccessActor revokedBy)
    {
        Guard.AgainstNull(revokedBy);

        return GetStatus(now) switch
        {
            TenantAccessGrantStatus.Revoked => null,
            TenantAccessGrantStatus.Active => On(new Revoked
            {
                RevokedAt = now,
                RevokedByIdentityId = revokedBy.IdentityId,
                RevokedBy = revokedBy.IdentityName,
                ReviewDueAt = Type == TenantAccessGrantType.Emergency ? GetReviewDueAt(now, _reviewWorkingDays) : null
            }),
            _ => throw new DomainException("Only an active grant can be revoked.")
        };
    }

    public Reviewed Review(EmergencyAccessReviewOutcome outcome, string notes, DateTimeOffset now, TenantAccessActor reviewedBy)
    {
        GuardAgainstOtherType();

        if (!GrantedAt.HasValue || GetStatus(now) is not (TenantAccessGrantStatus.Expired or TenantAccessGrantStatus.Revoked))
        {
            throw new DomainException("Emergency access can only be reviewed once it has ended.");
        }

        if (ReviewedAt.HasValue)
        {
            throw new DomainException("The emergency access has already been reviewed.");
        }

        if (IsSame(reviewedBy, RequestedBy) || IsSame(reviewedBy, GrantedBy))
        {
            throw new DomainException("Emergency access has to be reviewed by someone who neither requested nor approved it.");
        }

        return On(new Reviewed
        {
            Outcome = Enum.IsDefined(outcome) ? outcome : throw new ArgumentException("An outcome is required."),
            Notes = GetText(notes, MaximumReviewNotesLength, "note"),
            ReviewedAt = now,
            ReviewedByIdentityId = reviewedBy.IdentityId,
            ReviewedBy = reviewedBy.IdentityName
        });
    }

    /// <summary>
    ///     The law no longer prohibits telling the tenant.
    /// </summary>
    public NotificationReleased ReleaseNotification(DateTimeOffset now, TenantAccessActor releasedBy)
    {
        Guard.AgainstNull(releasedBy);

        if (!GrantedAt.HasValue || !IsNotificationWithheld)
        {
            throw new DomainException("There is no notification that is being withheld.");
        }

        return On(new NotificationReleased
        {
            ReleasedAt = now,
            ReleasedByIdentityId = releasedBy.IdentityId,
            ReleasedBy = releasedBy.IdentityName
        });
    }

    public ReviewAlerted RecordReviewAlert(DateTimeOffset now)
    {
        if (ReviewedAt.HasValue || ReviewAlertedAt.HasValue || !ReviewDueAt.HasValue || ReviewDueAt.Value > now)
        {
            throw new DomainException("The review is not overdue, or the alert has already been sent.");
        }

        return On(new ReviewAlerted
        {
            AlertedAt = now
        });
    }

    public bool IsAccessAllowed(Guid tenantId, string scope, bool isWrite, DateTimeOffset now)
    {
        return TenantId == tenantId && GetStatus(now) == TenantAccessGrantStatus.Active && Scopes.Contains(scope, StringComparer.Ordinal) && (IsWriteAllowed || !isWrite);
    }

    public TenantAccessGrantStatus GetStatus(DateTimeOffset now)
    {
        return GetStatus(now, LapsesAt, ExpiresAt, DeclinedAt, RevokedAt);
    }

    /// <summary>
    ///     Also used for the read model.  A grant has expired at the exact moment of its expiry.
    /// </summary>
    public static TenantAccessGrantStatus GetStatus(DateTimeOffset now, DateTimeOffset? lapsesAt, DateTimeOffset? expiresAt, DateTimeOffset? declinedAt, DateTimeOffset? revokedAt)
    {
        if (revokedAt.HasValue)
        {
            return TenantAccessGrantStatus.Revoked;
        }

        if (declinedAt.HasValue)
        {
            return TenantAccessGrantStatus.Declined;
        }

        if (expiresAt.HasValue)
        {
            return expiresAt.Value > now ? TenantAccessGrantStatus.Active : TenantAccessGrantStatus.Expired;
        }

        return lapsesAt.HasValue && lapsesAt.Value > now ? TenantAccessGrantStatus.Requested : TenantAccessGrantStatus.Lapsed;
    }

    private Requested Request(TenantAccessGrantType type, Guid tenantId, EmergencyAccessCategory? category, string ticketReference, string reason, IEnumerable<string> scopes, bool isWriteAllowed, int durationHours, string legalBasis, string legalBasisConfirmedBy, TenantAccessOptions options, DateTimeOffset now, TenantAccessActor requestedBy)
    {
        GuardAgainstExisting();
        Guard.AgainstNull(requestedBy);

        var requestedScopes = GetScopes(scopes);

        return On(new Requested
        {
            TenantId = Guard.AgainstEmpty(tenantId),
            Type = type,
            Application = TenantAccessApplication.GetName(requestedScopes[0]),
            TicketReference = GetText(ticketReference, MaximumTicketReferenceLength, "ticket reference"),
            Reason = GetText(reason, MaximumReasonLength, "reason"),
            Scopes = requestedScopes,
            IsWriteAllowed = isWriteAllowed,
            DurationHours = GetDurationHours(options, type, durationHours),
            RequestedAt = now,
            RequestedByIdentityId = requestedBy.IdentityId,
            RequestedBy = requestedBy.IdentityName,
            LapsesAt = now.Add(options.RequestValidity),
            Category = category,
            LegalBasis = legalBasis,
            LegalBasisConfirmedBy = legalBasisConfirmedBy
        });
    }

    private Granted GetGranted(Guid tenantId, TenantAccessGrantType type, string ticketReference, string reason, List<string> scopes, bool isWriteAllowed, int durationHours, TenantAccessOptions options, DateTimeOffset now, TenantAccessActor grantedBy, bool isUnapproved)
    {
        Guard.AgainstNull(grantedBy);

        var expiresAt = now.AddHours(durationHours);

        return new()
        {
            TenantId = tenantId,
            Type = type,
            Application = TenantAccessApplication.GetName(scopes[0]),
            TicketReference = ticketReference,
            Reason = reason,
            Scopes = scopes,
            IsWriteAllowed = isWriteAllowed,
            DurationHours = durationHours,
            GrantedAt = now,
            GrantedByIdentityId = grantedBy.IdentityId,
            GrantedBy = grantedBy.IdentityName,
            ExpiresAt = expiresAt,
            Category = Category,
            LegalBasis = LegalBasis,
            LegalBasisConfirmedBy = LegalBasisConfirmedBy,
            ReviewWorkingDays = type == TenantAccessGrantType.Emergency ? options.ReviewWorkingDays : 0,
            ReviewDueAt = type == TenantAccessGrantType.Emergency ? GetReviewDueAt(expiresAt, options.ReviewWorkingDays) : null,
            IsUnapproved = isUnapproved
        };
    }

    // Public holidays are not considered.
    private static DateTimeOffset GetReviewDueAt(DateTimeOffset endsAt, int reviewWorkingDays)
    {
        var result = endsAt;

        for (var workingDays = 0; workingDays < reviewWorkingDays;)
        {
            result = result.AddDays(1);

            if (result.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                workingDays++;
            }
        }

        return result;
    }

    private void GuardAgainstExisting()
    {
        if (TenantId != Guid.Empty)
        {
            throw new DomainException("The grant already exists.");
        }
    }

    private void GuardAgainstOtherType()
    {
        if (Type != TenantAccessGrantType.Emergency)
        {
            throw new DomainException("This is only possible for emergency access.");
        }
    }

    private void GuardAgainstDecided(DateTimeOffset now)
    {
        switch (GetStatus(now))
        {
            case TenantAccessGrantStatus.Requested:
            {
                return;
            }
            case TenantAccessGrantStatus.Lapsed:
            {
                throw new DomainException("The request has lapsed.  A new request is required.");
            }
            default:
            {
                throw new DomainException("The request has already been decided on.");
            }
        }
    }

    private static bool IsSame(TenantAccessActor actor, TenantAccessActor? other)
    {
        return Guard.AgainstNull(actor).IdentityId == other?.IdentityId;
    }

    private static string GetText(string? value, int maximumLength, string name)
    {
        var result = (value ?? string.Empty).Trim();

        if (result.Length == 0)
        {
            throw new ArgumentException($"A {name} is required.");
        }

        return result.Length <= maximumLength ? result : throw new ArgumentException($"The {name} may not be longer than {maximumLength} characters.");
    }

    private static List<string> GetScopes(IEnumerable<string>? scopes)
    {
        var result = (scopes ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        if (result.Count == 0)
        {
            throw new ArgumentException("At least one scope is required.");
        }

        return result.Select(TenantAccessApplication.GetName).Distinct().Count() == 1
            ? result
            : throw new ArgumentException("The scopes have to belong to the same application.");
    }

    private static int GetDurationHours(TenantAccessOptions options, TenantAccessGrantType type, int durationHours)
    {
        var choices = Guard.AgainstNull(options).GetDurationHours(type);

        return choices.Contains(durationHours) ? durationHours : throw new ArgumentException($"The duration has to be one of the following numbers of hours: {string.Join(", ", choices)}.");
    }

    private Requested On(Requested requested)
    {
        Guard.AgainstNull(requested);

        TenantId = requested.TenantId;
        Type = requested.Type;
        Application = requested.Application;
        TicketReference = requested.TicketReference;
        Reason = requested.Reason;
        Scopes = requested.Scopes.AsReadOnly();
        IsWriteAllowed = requested.IsWriteAllowed;
        DurationHours = requested.DurationHours;
        RequestedAt = requested.RequestedAt;
        RequestedBy = new(requested.RequestedByIdentityId, requested.RequestedBy);
        LapsesAt = requested.LapsesAt;
        Category = requested.Category;
        LegalBasis = requested.LegalBasis;
        LegalBasisConfirmedBy = requested.LegalBasisConfirmedBy;

        return requested;
    }

    private Granted On(Granted granted)
    {
        Guard.AgainstNull(granted);

        TenantId = granted.TenantId;
        Type = granted.Type;
        Application = granted.Application;
        TicketReference = granted.TicketReference;
        Reason = granted.Reason;
        Scopes = granted.Scopes.AsReadOnly();
        IsWriteAllowed = granted.IsWriteAllowed;
        DurationHours = granted.DurationHours;
        GrantedAt = granted.GrantedAt;
        GrantedBy = new(granted.GrantedByIdentityId, granted.GrantedBy);
        ExpiresAt = granted.ExpiresAt;
        Category = granted.Category;
        LegalBasis = granted.LegalBasis;
        LegalBasisConfirmedBy = granted.LegalBasisConfirmedBy;
        ReviewDueAt = granted.ReviewDueAt;
        IsUnapproved = granted.IsUnapproved;
        _reviewWorkingDays = granted.ReviewWorkingDays;

        return granted;
    }

    private Declined On(Declined declined)
    {
        DeclinedAt = Guard.AgainstNull(declined).DeclinedAt;

        return declined;
    }

    private Revoked On(Revoked revoked)
    {
        RevokedAt = Guard.AgainstNull(revoked).RevokedAt;
        ReviewDueAt = revoked.ReviewDueAt;

        return revoked;
    }

    private Reviewed On(Reviewed reviewed)
    {
        ReviewedAt = Guard.AgainstNull(reviewed).ReviewedAt;

        return reviewed;
    }

    private NotificationReleased On(NotificationReleased notificationReleased)
    {
        NotificationReleasedAt = Guard.AgainstNull(notificationReleased).ReleasedAt;

        return notificationReleased;
    }

    private ReviewAlerted On(ReviewAlerted reviewAlerted)
    {
        ReviewAlertedAt = Guard.AgainstNull(reviewAlerted).AlertedAt;

        return reviewAlerted;
    }
}
