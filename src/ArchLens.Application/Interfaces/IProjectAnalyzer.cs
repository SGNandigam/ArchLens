using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Analyzes a single project within a solution.
/// Accepts a Roslyn Project and Compilation via generic parameters to avoid
/// leaking Roslyn types into the Application layer contract.
/// </summary>
public interface IProjectAnalyzer
{
    Task<ProjectModel> AnalyzeAsync(object project, object compilation, CancellationToken cancellationToken = default);
}
