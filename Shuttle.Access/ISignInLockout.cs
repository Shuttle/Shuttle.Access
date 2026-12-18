namespace Shuttle.Access;

/// <summary>
///     Tracks failed password sign-ins per identity name and locks the name out once
///     <see cref="AccessOptions.SignInMaxFailedAttempts" /> is reached.
/// </summary>
public interface ISignInLockout
{
    Task<bool> IsLockedOutAsync(string identityName, CancellationToken cancellationToken = default);
    Task RegisterFailureAsync(string identityName, CancellationToken cancellationToken = default);
    Task ResetAsync(string identityName, CancellationToken cancellationToken = default);
}
