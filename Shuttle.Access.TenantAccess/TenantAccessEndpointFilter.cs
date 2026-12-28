using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Only affects sessions in the system tenant.  The access itself is checked by <see cref="ITenantAccessResolver" />;
///     `getTenantIdsAsync` is for the endpoints that do not use it.
/// </summary>
public class TenantAccessEndpointFilter(TenantAccessMetadata metadata, Func<EndpointFilterInvocationContext, ValueTask<IEnumerable<Guid>>>? getTenantIdsAsync = null) : IEndpointFilter
{
    private const string SpecificationTypeName = "Specification";

    private static readonly ConcurrentDictionary<(Type Type, string Name), PropertyInfo?> Properties = new();

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        Guard.AgainstNull(context);
        Guard.AgainstNull(next);

        var services = context.HttpContext.RequestServices;

        if (!services.GetRequiredService<ISessionContext>().IsSystemTenant(services.GetRequiredService<IOptions<AccessOptions>>().Value))
        {
            return await next(context);
        }

        var options = services.GetRequiredService<IOptions<TenantAccessApplicationOptions>>().Value;
        var tenantAccessService = services.GetRequiredService<ITenantAccessService>();

        tenantAccessService.Begin(metadata, TenantAccessOperation.GetName(context.HttpContext.GetEndpoint()), GetFilterNames(context.Arguments, options));

        object? result;

        try
        {
            if (getTenantIdsAsync != null)
            {
                var tenantAccessResolver = services.GetRequiredService<ITenantAccessResolver>();

                foreach (var tenantId in (await getTenantIdsAsync(context)).Where(item => item != Guid.Empty).Distinct())
                {
                    if (!await tenantAccessResolver.CanAccessAsync(tenantId, context.HttpContext.RequestAborted))
                    {
                        return Results.NotFound();
                    }
                }
            }

            result = await next(context);
        }
        catch (TenantAccessGrantRequiredException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (TenantAccessUnavailableException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            // Before anything is returned.  It is completed even when the caller has disconnected.
            await tenantAccessService.CompleteAsync(GetRecords(result, context.HttpContext, options), CancellationToken.None);
        }
        catch (TenantAccessUnavailableException)
        {
            return Results.Problem("The records that were accessed could not be logged, so they are not returned.  Any change may have been made.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return result;
    }

    // The values are left out, since they may contain personal data.
    private static List<string> GetFilterNames(IEnumerable<object?> arguments, TenantAccessApplicationOptions options)
    {
        var specification = arguments.FirstOrDefault(IsSpecification);

        if (specification == null)
        {
            return [];
        }

        var type = specification.GetType();
        var defaults = type.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(type) : null;

        return type.GetProperties()
            .Where(property => property.CanRead && property.GetIndexParameters().Length == 0 && !options.IsFilterIgnored(property.Name) && IsFilter(property.GetValue(specification), defaults == null ? null : property.GetValue(defaults)))
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsFilter(object? value, object? defaultValue)
    {
        return !Equals(value, defaultValue) && (value is string or not IEnumerable || ((IEnumerable)value).Cast<object?>().Any());
    }

    // a class with that name, or one that is derived from it
    private static bool IsSpecification(object? argument)
    {
        for (var type = argument?.GetType(); type != null; type = type.BaseType)
        {
            if (type.Name == SpecificationTypeName)
            {
                return true;
            }
        }

        return false;
    }

    private static List<TenantAccessRecord> GetRecords(object? result, HttpContext httpContext, TenantAccessApplicationOptions options)
    {
        // a handler that returns one of several typed results
        while (result is INestedHttpResult nestedResult)
        {
            result = nestedResult.Result;
        }

        if (result is IStatusCodeHttpResult { StatusCode: >= StatusCodes.Status400BadRequest } or null)
        {
            return [];
        }

        // a handler may also return the value itself
        var value = result is IValueHttpResult valueResult ? valueResult.Value : result is IResult ? null : result;

        if (value is IEnumerable items and not string)
        {
            return items.Cast<object?>().Select(item => GetRecord(item, options)).OfType<TenantAccessRecord>().ToList();
        }

        if (GetRecord(value, options) is { } record)
        {
            return [record];
        }

        // e.g. a record that was removed, or a file
        return httpContext.Request.RouteValues.TryGetValue("id", out var routeValue) && Guid.TryParse(routeValue?.ToString(), out var id) ? [new(id, null)] : [];
    }

    private static TenantAccessRecord? GetRecord(object? item, TenantAccessApplicationOptions options)
    {
        if (item == null || GetGuid(item, options.GetRecordIdPropertyNames()) is not { } id)
        {
            return null;
        }

        return new(id, GetGuid(item, options.GetRecordTenantIdPropertyNames()));
    }

    // the first of the properties that exists
    private static Guid? GetGuid(object item, IEnumerable<string> names)
    {
        var property = names.Select(name => Properties.GetOrAdd((item.GetType(), name), GetProperty)).FirstOrDefault(value => value != null);

        return property?.GetValue(item) is Guid value && value != Guid.Empty ? value : null;
    }

    private static PropertyInfo? GetProperty((Type Type, string Name) key)
    {
        var property = key.Type.GetProperty(key.Name);

        return property != null && (property.PropertyType == typeof(Guid) || property.PropertyType == typeof(Guid?)) ? property : null;
    }
}
