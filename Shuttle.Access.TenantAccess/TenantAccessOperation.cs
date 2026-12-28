using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;

namespace Shuttle.Access.TenantAccess;

public static class TenantAccessOperation
{
    /// <summary>
    ///     Returns the name under which the use of an endpoint is logged, from its first tag and the name of its handler, e.g.
    ///     `Employees.Search` for `PostSearch`.
    /// </summary>
    public static string GetName(Endpoint? endpoint)
    {
        var tag = endpoint?.Metadata.GetMetadata<ITagsMetadata>()?.Tags.FirstOrDefault() ?? "Unknown";
        var name = endpoint?.Metadata.GetMetadata<MethodInfo>()?.Name ?? "Unknown";

        name = name switch
        {
            "Post" => "Register",
            "Put" => "Update",
            _ when name.StartsWith("Post", StringComparison.Ordinal) => name[4..],
            _ when name.StartsWith("Put", StringComparison.Ordinal) => $"Update{name[3..]}",
            _ => name
        };

        return $"{tag}.{name}";
    }
}
