namespace Shuttle.Access.Server.v1.MessageHandlers;

public static class ClientConfigurationExtensions
{
    extension(Messages.v1.ClientConfiguration configuration)
    {
        public ClientConfiguration ToClientConfiguration()
        {
            ArgumentNullException.ThrowIfNull(configuration);

            return new()
            {
                DisplayName = configuration.DisplayName,
                IdentityId = configuration.IdentityId,
                GrantTypes = configuration.GrantTypes,
                Scopes = configuration.Scopes,
                JsonWebKeySet = configuration.JsonWebKeySet
            };
        }
    }
}
