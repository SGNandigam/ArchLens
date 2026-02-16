using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Analyzes an entire .NET solution using Roslyn workspace.
/// </summary>
public interface ISolutionAnalyzer
{
    Task<SolutionModel> AnalyzeAsync(string solutionPath, CancellationToken cancellationToken = default);
}
