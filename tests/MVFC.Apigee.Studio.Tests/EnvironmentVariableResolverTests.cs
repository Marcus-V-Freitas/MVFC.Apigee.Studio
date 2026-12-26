namespace MVFC.Apigee.Studio.Tests;

public sealed class EnvironmentVariableResolverTests
{
    [Fact]
    public void Resolve_ReplacesReferencedVariablesWithoutMutatingTemplate()
    {
        const string template = "https://{{API_HOST}}/v1/{{RESOURCE}}?key={{API_KEY}}";
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["API_HOST"] = "example.local",
            ["RESOURCE"] = "orders",
            ["API_KEY"] = "secret-123",
        };
        var missing = new HashSet<string>(StringComparer.Ordinal);

        var resolved = EnvironmentVariableResolver.Resolve(template, name => values.GetValueOrDefault(name), missing);

        resolved.Should().Be("https://example.local/v1/orders?key=secret-123");
        template.Should().Contain("{{API_HOST}}").And.Contain("{{API_KEY}}");
        missing.Should().BeEmpty();
    }

    [Fact]
    public void Resolve_SupportsWhitespaceInsideBracesAndLeavesPlainTextUntouched()
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);

        EnvironmentVariableResolver.Resolve("Bearer {{ TOKEN }}", _ => "abc", missing).Should().Be("Bearer abc");
        EnvironmentVariableResolver.Resolve("no placeholders", _ => throw new InvalidOperationException(), missing).Should().Be("no placeholders");
        missing.Should().BeEmpty();
    }

    [Fact]
    public void Resolve_WhenVariableIsMissing_CollectsAllMissingAndKeepsPlaceholder()
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);

        var resolved = EnvironmentVariableResolver.Resolve("{{MISSING_B}}:{{PRESENT}}:{{MISSING_A}}", name => name == "PRESENT" ? "ok" : null, missing);

        resolved.Should().Be("{{MISSING_B}}:ok:{{MISSING_A}}");
        missing.Should().BeEquivalentTo("MISSING_A", "MISSING_B");
    }

    [Fact]
    public void ResolveOrThrow_WhenVariableIsMissing_ThrowsWithSortedNames()
    {
        var act = () => EnvironmentVariableResolver.ResolveOrThrow("{{Z_VAR}}-{{A_VAR}}", _ => null);

        act.Should().Throw<InvalidOperationException>().WithMessage("*A_VAR, Z_VAR*");
    }

    [Fact]
    public void Resolve_WhenVariableIsEmptyString_TreatsAsDefined()
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);

        var resolved = EnvironmentVariableResolver.Resolve("prefix-{{EMPTY}}", _ => string.Empty, missing);

        resolved.Should().Be("prefix-");
        missing.Should().BeEmpty();
    }

    [Fact]
    public async Task CollectionRepository_PersistsReferencesInsteadOfResolvedValues()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var config = new ConfigurationBuilder().AddInMemoryCollection([new("WorkspacesRoot", temp.Root)]).Build();
        var repository = new HttpCollectionFileRepository(config, new FolderBrowser(config));
        var collection = RequestGroup.Create("Secrets").SaveRequest(new SavedHttpRequest(
            "r1",
            "Auth call",
            "",
            "POST",
            "{{BASE_URL}}/token",
            [new("Authorization", "Bearer {{API_TOKEN}}")],
            """{"secret":"{{CLIENT_SECRET}}"}"""));

        await repository.UpdateAsync(_ => [collection], ct);

        var raw = await File.ReadAllTextAsync(Path.Combine(temp.Root, HttpCollectionFileRepository.FileName), ct);
        raw.Should().Contain("{{BASE_URL}}").And.Contain("{{API_TOKEN}}").And.Contain("{{CLIENT_SECRET}}");
    }
}
