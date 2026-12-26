namespace MVFC.Apigee.Studio.Tests;

public sealed class RequestComposerTests
{
    [Fact]
    public async Task Compose_ResolvesUrlHeadersAndBodyAndKeepsTheTemplates()
    {
        var header = new HeaderEntry { Key = "Authorization", Value = "Bearer {{TOKEN}}" };

        var (request, variables) = Compose("{{BASE}}/v1?key={{TOKEN}}", [header], """{"s":"{{TOKEN}}"}""", ("BASE", "https://api.test/x"), ("TOKEN", "abc"));

        using var _ = request;
        request.RequestUri.Should().Be(new Uri("https://api.test/x/v1?key=abc"));
        request.Headers.GetValues("Authorization").Should().Equal("Bearer abc");
        (await BodyOf(request)).Should().Be("""{"s":"abc"}""");
        variables.Should().Equal("BASE", "TOKEN");
        header.Value.Should().Be("Bearer {{TOKEN}}");
    }

    [Theory]
    [InlineData("api-key")]
    [InlineData("api.key")]
    [InlineData("MISSING")]
    public void Compose_WhenAVariableIsMissing_FailsInsteadOfSendingTheReference(string name)
    {
        var act = () => Compose("http://localhost/", [new HeaderEntry { Key = "X", Value = "{{" + name + "}}" }], body: null);

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{name}*");
    }

    [Fact]
    public async Task Compose_EscapesInsideJsonStringsOnly()
    {
        const string body = """{"a\"b":"{{TEXT}}","n":{{NUMBER}},"o":{{OBJECT}}}""";

        var (request, _) = Compose("http://localhost/", [], body, ("TEXT", "a\"b\\c\nd"), ("NUMBER", "42"), ("OBJECT", """{"x":1}"""));

        using var __ = request;
        using var json = JsonDocument.Parse(await BodyOf(request));
        json.RootElement.GetProperty("a\"b").GetString().Should().Be("a\"b\\c\nd");
        json.RootElement.GetProperty("n").GetInt32().Should().Be(42);
        json.RootElement.GetProperty("o").GetProperty("x").GetInt32().Should().Be(1);
    }

    [Theory]
    [InlineData("application/x-www-form-urlencoded", "secret=a%22%26b")]
    [InlineData("text/plain", "secret=a\"&b")]
    public async Task Compose_FollowsTheContentTypeOfTheBody(string contentType, string expected)
    {
        var (request, _) = Compose("http://localhost/", [new HeaderEntry { Key = "content-type", Value = contentType }], "secret={{V}}", ("V", "a\"&b"));

        using var __ = request;
        (await BodyOf(request)).Should().Be(expected);
        request.Content!.Headers.GetValues("Content-Type").Should().Equal(contentType);
    }

    [Theory]
    [InlineData("http://localhost/?key={{V}}&x=1", "http://localhost/?key=p%26q%23r&x=1")]
    [InlineData("http://localhost/?x=1&key={{V}}", "http://localhost/?x=1&key=p%26q%23r")]
    public void Compose_EncodesTheValueOfAQueryParameter(string url, string expected)
    {
        var (request, _) = Compose(url, [], body: null, ("V", "p&q#r"));

        using var __ = request;
        request.RequestUri!.AbsoluteUri.Should().Be(expected);
    }

    [Fact]
    public void Compose_KeepsAWholeQueryOrPathAsItIs()
    {
        var (request, _) = Compose("http://localhost/{{PATH}}?{{QUERY}}", [], body: null, ("PATH", "a/b"), ("QUERY", "x=1&y=2"));

        using var __ = request;
        request.RequestUri!.AbsoluteUri.Should().Be("http://localhost/a/b?x=1&y=2");
    }

    [Theory]
    [InlineData("abc\r\nX-Injected: 1")]
    [InlineData("abc\n")]
    public void Compose_WhenAHeaderHasALineBreak_FailsWithoutShowingTheValue(string value)
    {
        var act = () => Compose("http://localhost/", [new HeaderEntry { Key = "Authorization", Value = "{{V}}" }], body: null, ("V", value));

        act.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("Authorization").And.NotContain("abc");
    }

    [Fact]
    public void Compose_ResolvesVariablesInsideOtherVariables()
    {
        var (request, variables) = Compose("{{BASE}}/x", [], body: null, ("BASE", "http://{{HOST}}"), ("HOST", "api.test"));

        using var __ = request;
        request.RequestUri.Should().Be(new Uri("http://api.test/x"));
        variables.Should().Equal("BASE", "HOST");
    }

    [Fact]
    public void Compose_WhenVariablesReferenceEachOther_Fails()
    {
        var act = () => Compose("{{A}}", [], body: null, ("A", "{{B}}"), ("B", "{{A}}"));

        act.Should().Throw<InvalidOperationException>().WithMessage("*ela mesma*");
    }

    private static (HttpRequestMessage Request, IReadOnlyCollection<string> Variables) Compose(
        string url, IEnumerable<HeaderEntry> headers, string? body, params (string Name, string Value)[] variables)
    {
        var values = variables.ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        return RequestComposer.Compose("POST", url, headers, body, name => values.GetValueOrDefault(name));
    }

    private static Task<string> BodyOf(HttpRequestMessage request) =>
        request.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
}
