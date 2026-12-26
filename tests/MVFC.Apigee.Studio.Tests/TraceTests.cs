namespace MVFC.Apigee.Studio.Tests;

public sealed class TraceTests
{
    [Fact]
    public void ParseTransactions_KeepsNamedFlowsAndSharedFlowNames()
    {
        var points = Parse("""
            { "id": "FlowInfo", "results": [ { "ActionResult": "DebugInfo", "properties": { "property": [ { "name": "proxy.flow.name", "value": "PreFlow" } ] } } ] },
            { "id": "FlowInfo", "results": [ { "ActionResult": "DebugInfo", "properties": { "property": [ { "name": "other", "value": "x" } ] } } ] },
            { "id": "FlowCallout", "results": [ { "ActionResult": "DebugInfo", "properties": { "property": [ { "name": "shared.flow.name", "value": "auth" } ] } } ] }
            """);

        points.Should().HaveCount(2);
        points[0].PolicyName.Should().Be("PreFlow");
        points[0].PointType.Should().Be("Flow");
        points[1].Description.Should().Be("Start auth");
    }

    [Fact]
    public void ParseTransactions_FailedExecution_IsFlaggedAsError()
    {
        var points = Parse("""
            { "id": "Execution", "results": [ { "ActionResult": "DebugInfo", "properties": { "property": [ { "name": "failed", "value": "true" } ] } } ] }
            """);

        points.Should().ContainSingle().Which.HasError.Should().BeTrue();
    }

    [Fact]
    public void ParseTransactions_WithUnexpectedRoot_ReturnsEmpty()
    {
        using var json = JsonDocument.Parse("[]");

        TraceJsonParser.ParseTransactions(json.RootElement).Should().BeEmpty();
    }

    [Fact]
    public void Export_WritesVariableNamesAndValues()
    {
        var tx = new TraceTransaction
        {
            MessageId = "m1",
            Points =
            [
                new TracePoint
                {
                    VariablesRead = [("a", "1")],
                    VariablesSet = [("b", "2", true)],
                    VariablesRemoved = [("c", false)],
                },
            ],
        };

        using var json = JsonDocument.Parse(TraceExporter.ToJson(tx));

        var point = json.RootElement.GetProperty("Points")[0];
        point.GetProperty("VariablesRead")[0].GetProperty("Value").GetString().Should().Be("1");
        point.GetProperty("VariablesSet")[0].GetProperty("Success").GetBoolean().Should().BeTrue();
        point.GetProperty("VariablesRemoved")[0].GetProperty("Name").GetString().Should().Be("c");
    }

    [Theory]
    [InlineData("{}", 0)]
    [InlineData("""{ "deployments": [ { "apiProxy": "orders", "revision": 3 } ] }""", 1)]
    [InlineData("""[ { "apiProxy": "orders", "revision": "3" } ]""", 1)]
    public async Task ListDeployedApis_AcceptsKnownShapes(string body, int expected)
    {
        using var http = StubHttp(body);
        var client = new ApigeeTraceClient(http, NullLogger<ApigeeTraceClient>.Instance);

        var apis = await client.ListDeployedApisAsync("local", TestContext.Current.CancellationToken);

        apis.Should().HaveCount(expected).And.NotContain(a => a.Revision != "3");
    }

    [Fact]
    public async Task GetProducts_WhenResponseIsNotAnArray_ReturnsNull()
    {
        using var http = StubHttp("{}");
        var client = new ApigeeEmulatorClient(http, new ConfigurationBuilder().Build(), NullLogger<ApigeeEmulatorClient>.Instance);

        (await client.GetProductsAsync(TestContext.Current.CancellationToken)).Should().BeNull();
    }

    private static IReadOnlyList<TracePoint> Parse(string points)
    {
        using var json = JsonDocument.Parse($$"""{ "Messages": [ { "messageId": "m1", "point": [ {{points}} ] } ] }""");
        return TraceJsonParser.ParseTransactions(json.RootElement).Should().ContainSingle().Subject.Points;
    }

    private static HttpClient StubHttp(string body) =>
        new(new StubHandler(body)) { BaseAddress = new Uri("http://localhost") };

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
