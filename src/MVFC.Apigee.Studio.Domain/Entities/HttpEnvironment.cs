namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents a set of variables, such as the ones of the development environment.
/// </summary>
/// <param name="Id">Stable identifier.</param>
/// <param name="Name">Environment name.</param>
/// <param name="Variables">Variables of the environment.</param>
public sealed record HttpEnvironment(string Id, string Name, IReadOnlyList<HttpVariable> Variables);
