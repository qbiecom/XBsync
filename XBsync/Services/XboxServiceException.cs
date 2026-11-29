using System.Net;

namespace XBsync.Services;

public sealed class XboxServiceException : Exception
{
    public bool IsPermissionDenied { get; }
    public HttpStatusCode? StatusCode { get; }
    internal StorageOutcome? DiagnosticOutcome { get; init; }

    public XboxServiceException(string message, bool isPermissionDenied = false, HttpStatusCode? statusCode = null) : base(message)
    {
        IsPermissionDenied = isPermissionDenied;
        StatusCode = statusCode;
    }
}
