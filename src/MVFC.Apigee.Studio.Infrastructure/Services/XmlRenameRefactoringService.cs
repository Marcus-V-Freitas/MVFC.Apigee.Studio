namespace MVFC.Apigee.Studio.Infrastructure.Services;

/// <summary>
/// XML-based implementation of <see cref="IRenameRefactoringService"/>.
/// </summary>
public sealed class XmlRenameRefactoringService : IRenameRefactoringService
{
    private static readonly string[] _endpointFolders = ["proxies", "targets"];

    /// <summary>
    /// Renames a policy file and updates all references to it within the proxy bundle.
    /// </summary>
    /// <param name="workspaceRoot">The root path of the workspace.</param>
    /// <param name="proxyName">The name of the API proxy.</param>
    /// <param name="oldPolicyName">The current name of the policy.</param>
    /// <param name="newPolicyName">The new name for the policy.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A list of modified files (relative paths).</returns>
    /// <exception cref="DirectoryNotFoundException">Thrown if the proxy root directory is not found.</exception>
    /// <exception cref="FileNotFoundException">Thrown if the policy file is not found.</exception>
    /// <exception cref="ArgumentException">Thrown if the new policy name is not a valid file name.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the new policy name already exists.</exception>
    public async Task<IReadOnlyList<string>> RenamePolicyAsync(
        string workspaceRoot,
        string proxyName,
        string oldPolicyName,
        string newPolicyName,
        CancellationToken ct = default)
    {
        FileNameGuard.EnsureValid(newPolicyName, nameof(newPolicyName));

        var proxyRoot = ResolveProxyRoot(workspaceRoot, proxyName);
        var policiesDir = Path.Combine(proxyRoot, "policies");
        var modified = new List<string>();

        // 1. Rename physical file
        var oldFile = Path.Combine(policiesDir, $"{oldPolicyName}.xml");
        var newFile = Path.Combine(policiesDir, $"{newPolicyName}.xml");

        if (!File.Exists(oldFile))
        {
            throw new FileNotFoundException($"Policy file not found: {oldFile}");
        }

        // On case-insensitive file systems a case-only rename finds the old file itself.
        var isCaseOnlyRename = string.Equals(oldPolicyName, newPolicyName, StringComparison.OrdinalIgnoreCase);
        if (!isCaseOnlyRename && File.Exists(newFile))
        {
            throw new InvalidOperationException($"A policy named '{newPolicyName}' already exists.");
        }

        // Parse everything first: malformed XML must abort before any file is touched.
        var policyDoc = XDocument.Load(oldFile);
        var endpoints = LoadEndpoints(proxyRoot);

        File.Move(oldFile, newFile);
        modified.Add(Path.GetRelativePath(proxyRoot, newFile));

        // 2. Update 'name' attribute in the policy file itself
        await UpdatePolicyNameAttributeAsync(policyDoc, newFile, oldPolicyName, newPolicyName);

        // 3. Update references in endpoints
        foreach (var (path, doc) in endpoints)
        {
            if (await ReplaceStepNameAsync(doc, path, oldPolicyName, newPolicyName))
                modified.Add(Path.GetRelativePath(proxyRoot, path));
        }

        return modified;
    }

    private static string ResolveProxyRoot(string workspaceRoot, string proxyName)
    {
        var proxyRoot = Path.Combine(workspaceRoot, "apiproxies", proxyName, "apiproxy");

        if (!Directory.Exists(proxyRoot))
        {
            proxyRoot = Path.Combine(workspaceRoot, "apiproxy");
        }

        if (!Directory.Exists(proxyRoot))
        {
            throw new DirectoryNotFoundException($"Proxy root directory not found. Tried: {Path.Combine(workspaceRoot, "apiproxies", proxyName, "apiproxy")} and {Path.Combine(workspaceRoot, "apiproxy")}");
        }

        return proxyRoot;
    }

    private static List<(string Path, XDocument Document)> LoadEndpoints(string proxyRoot) =>
        [.. _endpointFolders
            .Select(folder => Path.Combine(proxyRoot, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "*.xml"))
            .Select(path => (path, XDocument.Load(path))),];

    /// <summary>
    /// Updates the 'name' attribute of the root element in a policy XML file.
    /// </summary>
    private static async Task UpdatePolicyNameAttributeAsync(
        XDocument doc, string filePath, string oldName, string newName)
    {
        var root = doc.Root;
        if (root != null && string.Equals(root.Attribute("name")?.Value, oldName, StringComparison.Ordinal))
        {
            root.SetAttributeValue("name", newName);
            await SaveAsync(doc, filePath);
        }
    }

    /// <summary>
    /// Replaces occurrences of a step name in an endpoint XML file.
    /// </summary>
    private static async Task<bool> ReplaceStepNameAsync(
        XDocument doc, string filePath, string oldName, string newName)
    {
        var steps = doc.Descendants("Step")
                      .SelectMany(s => s.Elements("Name"))
                      .Where(n => string.Equals(n.Value.Trim(), oldName, StringComparison.Ordinal))
                      .ToList();

        if (steps.Count == 0)
        {
            return false;
        }

        foreach (var nameEl in steps)
        {
            nameEl.Value = newName;
        }

        await SaveAsync(doc, filePath);
        return true;
    }

    /// <summary>
    /// Writes the document as UTF-8 without BOM, keeping the XML declaration only when the original had one.
    /// </summary>
    private static async Task SaveAsync(XDocument doc, string filePath)
    {
        var xml = doc.Declaration is null
            ? doc.ToString()
            : $"{doc.Declaration}{Environment.NewLine}{doc}";
        await File.WriteAllTextAsync(filePath, xml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
