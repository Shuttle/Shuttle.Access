namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     The identifiers of the records that were returned or changed; never their names or content.
/// </summary>
public class AddTenantAccessRecords
{
    public List<Guid> RecordIds { get; set; } = [];
}
