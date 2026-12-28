namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     An area of an application to which access can be given.
/// </summary>
public class TenantAccessScope
{
    /// <summary>
    ///     In the form `application://area`, in lower case, e.g. `broadsheet://employees`.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;
    public bool IsWriteAvailable { get; set; }
}
