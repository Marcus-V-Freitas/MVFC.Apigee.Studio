namespace MVFC.Apigee.Studio.Domain.Interfaces;

/// <summary>
/// Stores the variables of the HTTP Client on this machine, away from the collections.
/// </summary>
public interface IHttpVariableRepository
{
    /// <summary>
    /// Gets the saved variables.
    /// </summary>
    Task<HttpVariableSettings> GetAsync(CancellationToken ct = default);

    /// <summary>
    /// Applies a change to what is currently stored and returns the result.
    /// </summary>
    Task<HttpVariableSettings> UpdateAsync(Func<HttpVariableSettings, HttpVariableSettings> change, CancellationToken ct = default);
}
