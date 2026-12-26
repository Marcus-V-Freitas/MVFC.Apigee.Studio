namespace MVFC.Apigee.Studio.Tests;

public sealed class VariablesApprovalTests
{
    private const string Url = "https://api.test/orders";

    private readonly SessionStateService _session = new();
    private readonly List<string> _sent = [];

    [Theory]
    [InlineData("global")]
    [InlineData("environment")]
    [InlineData("system")]
    public async Task Send_ToAnotherAddress_AsksWithNamesAndAddressOnly(string source)
    {
        var name = "STUDIO_TEST_" + Guid.NewGuid().ToString("N");
        var settings = source switch
        {
            "global" => Globals((name, "the-value")),
            "environment" => new HttpVariableSettings([], [new("e", "Dev", [new(name, "the-value")])], "e"),
            _ => HttpVariableSettings.Empty,
        };
        if (source == "system")
            Environment.SetEnvironmentVariable(name, "the-value");

        try
        {
            var page = await OpenAsync(Url + "?key={{" + name + "}}", settings);
            await page.SendRequest();

            _sent.Should().BeEmpty();
            page.PendingApproval.Should().Be(new VariablesApproval("https://api.test", name));
            page.PendingApproval!.ToString().Should().NotContain("the-value");

            await page.ApproveAndSend();

            _sent.Should().Equal(Url + "?key=the-value");
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public async Task Send_AfterApproval_AsksAgainOnlyForAnotherAddressOrOtherVariables()
    {
        var settings = Globals(("A", "1"), ("B", "2"));
        var page = await OpenAsync(Url + "?x={{A}}", settings);
        await page.SendRequest();
        await page.ApproveAndSend();

        // Another path of the same address, after leaving the page and coming back.
        page = await OpenAsync("https://api.test/other?x={{A}}", settings);
        await page.SendRequest();
        page.PendingApproval.Should().BeNull();
        _sent.Should().HaveCount(2);

        foreach (var changed in new[] { "https://other.test/?x={{A}}", "http://api.test/?x={{A}}", "https://api.test:8443/?x={{A}}", Url + "?x={{B}}", Url + "?x={{A}}&y={{B}}" })
        {
            page = await OpenAsync(changed, settings);
            await page.SendRequest();
            page.PendingApproval.Should().NotBeNull(changed);
        }

        _sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task Send_ListsTheVariablesReferencedByOtherVariables()
    {
        var page = await OpenAsync("{{BASE}}/x", Globals(("BASE", "https://{{HOST}}"), ("HOST", "api.test")));

        await page.SendRequest();

        page.PendingApproval.Should().Be(new VariablesApproval("https://api.test", "BASE, HOST"));
    }

    [Theory]
    [InlineData("http://localhost:8998/?x={{A}}")]
    [InlineData("http://127.0.0.1/?x={{A}}")]
    [InlineData("https://api.test/without-variables")]
    public async Task Send_ToThisMachineOrWithoutVariables_DoesNotAsk(string url)
    {
        var page = await OpenAsync(url, Globals(("A", "1")));

        await page.SendRequest();

        page.PendingApproval.Should().BeNull();
        _sent.Should().ContainSingle();
    }

    private static HttpVariableSettings Globals(params (string Name, string Value)[] variables) =>
        new([.. variables.Select(v => new HttpVariable(v.Name, v.Value))], [], null);

    private async Task<ApiClientHarness> OpenAsync(string url, HttpVariableSettings settings)
    {
        _session.Set("apiclient:url", url);
        var collections = Substitute.For<IHttpCollectionRepository>();
        collections.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
        var variables = Substitute.For<IHttpVariableRepository>();
        variables.GetAsync(Arg.Any<CancellationToken>()).Returns(settings);
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new RecordingHandler(_sent)));

        var page = new ApiClientHarness
        {
            HttpFactory = http,
            Config = new ConfigurationBuilder().Build(),
            SessionState = _session,
            CollectionRepository = collections,
            VariableRepository = variables,
            Toast = new ToastService(),
        };
        await page.OpenAsync();
        return page;
    }
}
