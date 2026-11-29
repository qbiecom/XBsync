using System.Net;
using XBsync.Models;
using XBsync.Services;

const string fixtureXuid = "123456789";
const string fixtureScid = "11111111-2222-3333-4444-555555555555";
const string atom = "01234567-89ab-cdef-0123-456789abcdef,binary";
var game = new GameTitle("1234", "Fixture game", fixtureScid, "Fixture_pfn", null);
var token = CancellationToken.None;

using var http = new HttpClient(new FixtureHandler(request =>
{
    var uri = request.RequestUri!;
    Require(uri.Host == "titlestorage.xboxlive.com", "Storage host changed");
    Require(request.Headers.GetValues("x-xbl-contract-version").Single() == "107", "Storage contract changed");
    Require(request.Headers.GetValues("x-xbl-pfn").Single() == "Fixture_pfn", "PFN header missing");
    var root = $"/connectedstorage/users/xuid({fixtureXuid})/scids/{fixtureScid}";
    return uri.AbsolutePath switch
    {
        var path when path == root && uri.Query == "" => Json("""
            {"blobs":[],"pagingInfo":{"continuationToken":"fixture next"}}
            """),
        var path when path == root && uri.Query == "?continuationToken=fixture%20next" => Json("""
            {"blobs":[{"fileName":"fixture-container","displayName":"Fixture save","eTag":"fixture-container-tag"}]}
            """),
        var path when path == root + "/fixture-container" => Json($$$"""
            {"atoms":{"fixture.sav":"{{{atom}}}"}}
            """),
        var path when path == root + "/" + Uri.EscapeDataString(atom) => new(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([1, 2, 3])
        },
        _ => throw new InvalidOperationException("Unexpected fixture request")
    };
}));
using var cloud = new CloudSaveService(http, new XboxAuthenticationService(DateTimeOffset.UtcNow.AddHours(1)));
var container = (await cloud.GetContainersAsync(fixtureXuid, game, token)).Single();
Require(container.Id == "fixture-container" && container.Name == "Fixture save", "Container metadata or pagination failed");
var file = (await cloud.GetFilesAsync(fixtureXuid, game, container, token)).Single();
Require(file.Name == "fixture.sav" && file.Size == 3, "File metadata failed");
using var downloaded = new MemoryStream();
await cloud.DownloadAsync(fixtureXuid, game, file, downloaded, null, token);
Require(downloaded.ToArray().SequenceEqual(new byte[] { 1, 2, 3 }), "Download changed the fixture bytes");

using var packed = new MemoryStream();
await cloud.DownloadPackedAsync(fixtureXuid, game, [container], packed, 1, null, token);
var output = Directory.CreateTempSubdirectory("xbsync-storage-check-");
try
{
    packed.Position = 0;
    await cloud.ExtractPackedAsync(packed, output.FullName, token);
    packed.Position = 0;
    await cloud.ExtractPackedAsync(packed, output.FullName, token);
    Require(output.GetFiles("*", SearchOption.AllDirectories).Length == 2, "Extract overwrote a file");
}
finally { output.Delete(recursive: true); }

Require(await ListOutcome(_ => Json("""{"blobs":[]}""")) == StorageOutcome.Empty, "A valid empty list must be reported as empty");
Require(await ListOutcome(_ => Json("""{"blobs":[],"pagingInfo":[]}""")) == StorageOutcome.InvalidResponse, "Malformed pagination reported as empty");
Require(await ListOutcome(_ => Json("""{"error":"fixture error"}""")) == StorageOutcome.InvalidResponse, "Missing list reported as empty");
Require(await ListOutcome(_ => Json("""{"blobs":[{"fileName":"../fixture"}]}""")) == StorageOutcome.InvalidResponse, "Unsafe service path accepted");
Require(await ListOutcome(_ => new(HttpStatusCode.Unauthorized)) == StorageOutcome.AuthenticationRejected, "HTTP 401 classification failed");
Require(await ListOutcome(_ => new(HttpStatusCode.Forbidden)) == StorageOutcome.AccessDenied, "HTTP 403 classification failed");
Require(await ListOutcome(_ => new(HttpStatusCode.NotFound)) == StorageOutcome.EndpointUnavailable, "HTTP 404 classification failed");
Require(await ListOutcome(_ => new(HttpStatusCode.ServiceUnavailable)) == StorageOutcome.ServiceFailure, "HTTP 503 classification failed");
Require(await ListOutcome(_ => throw new HttpRequestException("fixture-network-error")) == StorageOutcome.NetworkFailure, "Network failure classification failed");
Require(await ListOutcome(_ => throw new TaskCanceledException()) == StorageOutcome.Timeout, "Timeout classification failed");
Require(await ListOutcome(_ => throw new InvalidOperationException("Unexpected network request"), expired: true)
    == StorageOutcome.AuthenticationExpired, "Expired session classification failed");

var report = StorageDiagnostic.FromFailure(true, new XboxServiceException($"{fixtureXuid} fixture-session-token fixture.sav", true, HttpStatusCode.Forbidden))
    .ToShareableText();
Require(report.Contains("AccessDenied") && report.Contains("403") && report.Contains("not queried"), "Diagnostic omitted outcome or service scope");
Require(!report.Contains(fixtureXuid) && !report.Contains("fixture-") && !report.Contains("fixture.sav"), "Diagnostic leaked fixture identifiers");
Console.WriteLine("Offline Connected Storage checks passed.");

async Task<StorageOutcome> ListOutcome(Func<HttpRequestMessage, HttpResponseMessage> respond, bool expired = false)
{
    using var client = new HttpClient(new FixtureHandler(respond));
    using var service = new CloudSaveService(client, new XboxAuthenticationService(DateTimeOffset.UtcNow.AddHours(expired ? -1 : 1)));
    try
    {
        var containers = await service.GetContainersAsync(fixtureXuid, game, token);
        return containers.Count == 0 ? StorageOutcome.Empty : StorageOutcome.ContainersFound;
    }
    catch (XboxServiceException failure)
    {
        return StorageDiagnostic.FromFailure(true, failure).Outcome;
    }
}

static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

internal sealed class FixtureHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head)
            throw new InvalidOperationException("Unexpected write request");
        return Task.FromResult(respond(request));
    }
}
