namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Answers each HTTP request with the next body of the list.
/// </summary>
public sealed class QueueHandler(params string[] bodies) : HttpMessageHandler
{
    private readonly Queue<string> _bodies = new(bodies);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_bodies.Dequeue()) });
}
