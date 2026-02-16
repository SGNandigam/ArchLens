using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Detects architectural issues in the solution model.
/// Implements the Strategy pattern — multiple detectors are registered and run.
/// </summary>
public interface IArchitecturalDetector
{
    string DetectorName { get; }
    List<ArchitecturalIssue> Detect(SolutionModel solution);
}
