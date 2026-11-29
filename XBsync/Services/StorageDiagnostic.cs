using System.Net;

namespace XBsync.Services;

internal enum StorageOutcome
{
    NoStorageIdentity, ContainersFound, Empty, AuthenticationExpired, AuthenticationRejected,
    AccessDenied, EndpointUnavailable, NetworkFailure, Timeout, InvalidResponse, ServiceFailure
}

internal sealed record StorageDiagnostic(bool DuringListing, StorageOutcome Outcome, HttpStatusCode? StatusCode = null)
{
    internal static StorageDiagnostic FromFailure(bool duringListing, Exception exception)
    {
        var failure = exception as XboxServiceException;
        var status = failure?.StatusCode;
        var outcome = failure?.DiagnosticOutcome ?? (status switch
        {
            HttpStatusCode.Unauthorized => StorageOutcome.AuthenticationRejected,
            HttpStatusCode.Forbidden => StorageOutcome.AccessDenied,
            HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented
                when duringListing => StorageOutcome.EndpointUnavailable,
            _ when exception is HttpRequestException or IOException => StorageOutcome.NetworkFailure,
            _ when exception is OperationCanceledException => StorageOutcome.Timeout,
            _ => StorageOutcome.ServiceFailure
        });
        return new(duringListing, outcome, status);
    }

    internal string ToShareableText() => string.Join(Environment.NewLine,
        "XBsync storage diagnostic v1",
        "Legacy Xbox 360 storage: unsupported by XBsync; not queried",
        $"Stage: {(DuringListing ? "Modern Connected Storage container listing" : "Connected Storage identity resolution")}",
        $"Outcome: {Outcome}",
        $"HTTP status: {((int?)StatusCode)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not recorded"}");
}
