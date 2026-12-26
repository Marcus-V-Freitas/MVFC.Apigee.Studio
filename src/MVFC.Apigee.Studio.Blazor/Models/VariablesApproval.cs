namespace MVFC.Apigee.Studio.Blazor.Models;

/// <summary>
/// Environment variables sent to an address by the HTTP Client.
/// </summary>
/// <param name="Address">Scheme, host and port.</param>
/// <param name="Variables">Names of the variables, without their values.</param>
internal sealed record VariablesApproval(string Address, string Variables);
