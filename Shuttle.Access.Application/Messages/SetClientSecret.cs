using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class SetClientSecret(Guid id, byte[] secretHash, DateTimeOffset? expiresAt, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);

    /// <summary>
    ///     The secret hashed with <see cref="IHashingService.HashPassword" />.
    /// </summary>
    public byte[] SecretHash { get; } = Guard.AgainstEmpty(secretHash).ToArray();

    public DateTimeOffset? ExpiresAt { get; } = expiresAt;
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
