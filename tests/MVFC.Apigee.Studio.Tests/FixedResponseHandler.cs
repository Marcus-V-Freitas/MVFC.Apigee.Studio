namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Answers every request with the same text, without using the network. Null means nobody is listening.
/// </summary>
internal sealed class FixedResponseHandler(string? response) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        response is null
            ? throw new HttpRequestException("Connection refused")
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) });
}
