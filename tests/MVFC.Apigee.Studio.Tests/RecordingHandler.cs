namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Records the addresses requested, without using the network.
/// </summary>
internal sealed class RecordingHandler(List<string> requests) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        requests.Add(request.RequestUri!.AbsoluteUri);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }
}
