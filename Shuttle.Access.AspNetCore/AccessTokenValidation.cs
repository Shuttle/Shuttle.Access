namespace Shuttle.Access.AspNetCore;

public enum AccessTokenValidation
{
    /// <summary>
    ///     Every credential is forwarded to the Shuttle.Access web API (`GET /v1/sessions/self`), which validates it;
    ///     the resolved session is cached per `Authorization` header.
    /// </summary>
    Delegated = 0,

    /// <summary>
    ///     A bearer token issued by the Shuttle.Access authorization server is validated in-process against the
    ///     server's discovery document and JSON Web Key Set.  The session (with its permissions) is fetched once per
    ///     session id (`sid`) and cached until Shuttle.Access publishes a change, so there is no call to Shuttle.Access
    ///     per request.  Any other credential is delegated.
    /// </summary>
    Local = 1
}
