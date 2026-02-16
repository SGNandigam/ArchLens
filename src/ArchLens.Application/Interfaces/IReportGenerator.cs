using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Generates output reports in a specific format.
/// </summary>
public interface IReportGenerator
{
    string Format { get; }
    Task GenerateAsync(AnalysisResult result, string outputDirectory, CancellationToken cancellationToken = default);
}
