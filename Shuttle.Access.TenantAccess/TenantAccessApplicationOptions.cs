using Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessApplicationOptions
{
    private static readonly IReadOnlyList<string> DefaultIgnoredFilterNames = ["TenantId", "MaximumRows", "PageNumber"];
    private static readonly IReadOnlyList<string> DefaultRecordIdPropertyNames = ["Id", "EventId"];
    private static readonly IReadOnlyList<string> DefaultRecordTenantIdPropertyNames = ["OwnerTenantId", "TenantId"];

    /// <summary>
    ///     The part of the scopes before `://`, e.g. `sample`.
    /// </summary>
    public string Application { get; set; } = string.Empty;

    /// <summary>
    ///     The areas to which access can be given.  They are registered with Shuttle.Access each time that the application
    ///     starts, and their names are stored there, so a name may not be changed.
    /// </summary>
    public List<TenantAccessScope> Scopes { get; set; } = [];

    public TenantAccessMode Mode { get; set; } = TenantAccessMode.Enforced;

    /// <summary>
    ///     The full names of the messages of Shuttle.Access that have to be sent to the inbox of the application, e.g.
    ///     `Shuttle.Access.Messages.v1.TenantAccessRevoked`.  No inbox is required when it is empty.
    /// </summary>
    public List<string> MessageTypes { get; set; } = [];

    /// <summary>
    ///     The properties of a specification that are not logged as filters, in addition to `TenantId`, `MaximumRows` and
    ///     `PageNumber`.
    /// </summary>
    public List<string> IgnoredFilterNames { get; set; } = [];

    /// <summary>
    ///     The properties that may contain the identifier of a returned record; the first one that exists is used.  `Id` and
    ///     `EventId` when empty: configuration adds to a list rather than replacing it, so the defaults cannot be the initial
    ///     value.
    /// </summary>
    public List<string> RecordIdPropertyNames { get; set; } = [];

    /// <summary>
    ///     The properties that may contain the tenant of a returned record.  `OwnerTenantId` and `TenantId` when empty.
    /// </summary>
    public List<string> RecordTenantIdPropertyNames { get; set; } = [];

    public bool IsFilterIgnored(string name)
    {
        return DefaultIgnoredFilterNames.Contains(name) || IgnoredFilterNames.Contains(name);
    }

    public IReadOnlyList<string> GetRecordIdPropertyNames()
    {
        return RecordIdPropertyNames.Count > 0 ? RecordIdPropertyNames : DefaultRecordIdPropertyNames;
    }

    public IReadOnlyList<string> GetRecordTenantIdPropertyNames()
    {
        return RecordTenantIdPropertyNames.Count > 0 ? RecordTenantIdPropertyNames : DefaultRecordTenantIdPropertyNames;
    }
}
