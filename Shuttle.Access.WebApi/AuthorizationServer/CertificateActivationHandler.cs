using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Keeps a certificate whose <see cref="CertificateOptions.ActivateAt" /> lies in the future from signing or
///     encrypting tokens.  OpenIddict otherwise uses the certificate that expires last, i.e. a newly added one at once,
///     before resource servers have seen it in the JSON Web Key Set.
/// </summary>
public class CertificateActivationHandler(ICertificateActivationSchedule certificateActivationSchedule) : IOpenIddictServerHandler<GenerateTokenContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<GenerateTokenContext>()
        .UseSingletonHandler<CertificateActivationHandler>()
        .SetOrder(OpenIddictServerHandlers.Protection.AttachSecurityCredentials.Descriptor.Order + 1)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(GenerateTokenContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.SigningCredentials != null && !certificateActivationSchedule.IsActive(context.SigningCredentials.Key))
        {
            var selected = context.SigningCredentials;

            context.SigningCredentials = context.Options.SigningCredentials.FirstOrDefault(item =>
                item.Key.GetType() == selected.Key.GetType() &&
                item.Algorithm == selected.Algorithm &&
                certificateActivationSchedule.IsActive(item.Key)) ?? selected;
        }

        if (context.EncryptionCredentials != null && !certificateActivationSchedule.IsActive(context.EncryptionCredentials.Key))
        {
            var selected = context.EncryptionCredentials;

            context.EncryptionCredentials = context.Options.EncryptionCredentials.FirstOrDefault(item =>
                item.Key.GetType() == selected.Key.GetType() &&
                item.Alg == selected.Alg &&
                item.Enc == selected.Enc &&
                certificateActivationSchedule.IsActive(item.Key)) ?? selected;
        }

        return ValueTask.CompletedTask;
    }
}
