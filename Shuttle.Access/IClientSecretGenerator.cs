namespace Shuttle.Access;

public interface IClientSecretGenerator
{
    /// <summary>
    ///     Returns a new, cryptographically random client secret.
    /// </summary>
    string Generate();
}
