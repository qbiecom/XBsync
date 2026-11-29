using XBsync.Models;

namespace XBsync.Services;

// The fixture build links the real storage code without loading Windows credentials.
public sealed class XboxAuthenticationService(DateTimeOffset expiresAt)
{
    internal XboxSession CurrentSession { get; } = new(expiresAt);
}

internal sealed class XboxSession(DateTimeOffset expiresAt)
{
    internal DateTimeOffset ExpiresAt { get; } = expiresAt;
    internal string UserHash => "fixture-user-hash";
    internal string Token => "fixture-session-token";
}
