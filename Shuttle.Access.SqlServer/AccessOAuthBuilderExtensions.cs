using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shuttle.Contract;
using Shuttle.OAuth;

namespace Shuttle.Access.SqlServer;

public static class AccessOAuthBuilderExtensions
{
    extension(OAuthBuilder oauthBuilder)
    {
        /// <summary>
        ///     Stores upstream OAuth grants in the Shuttle.Access SQL Server database (`access.OAuthGrant`), so that the
        ///     provider callback may be handled by any instance and each grant may be redeemed only once.  Requires
        ///     `AddAccess().UseSqlServer()`.
        /// </summary>
        public OAuthBuilder UseSqlServerOAuthGrantRepository()
        {
            Guard.AgainstNull(oauthBuilder);

            oauthBuilder.Services.RemoveAll<IOAuthGrantRepository>();
            oauthBuilder.Services.AddSingleton<IOAuthGrantRepository, OAuthGrantRepository>();

            return oauthBuilder;
        }
    }
}
