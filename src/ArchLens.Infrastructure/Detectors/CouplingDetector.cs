using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Detectors;

/// <summary>
/// Detects high coupling hotspots by computing afferent (Ca) and efferent (Ce) coupling
/// for each type. High Ce indicates a type that depends on too many others.
/// Also detects cross-project tight coupling.
/// </summary>
public sealed class CouplingDetector : IArchitecturalDetector
{
    private readonly ILogger<CouplingDetector> _logger;

    private const int HighEfferentCouplingThreshold = 12;
    private const int CrossProjectCouplingThreshold = 8;

    public CouplingDetector(ILogger<CouplingDetector> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string DetectorName => "CouplingDetector";

    public List<ArchitecturalIssue> Detect(SolutionModel solution)
    {
        var issues = new List<ArchitecturalIssue>();

        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .ToList();

        var typeProject = allTypes.ToDictionary(
            t => t.FullName,
            t => t.ProjectName,
            StringComparer.OrdinalIgnoreCase);

        foreach (var type in allTypes)
        {
            if (type.Kind is TypeKind.Interface or TypeKind.Enum or TypeKind.Delegate)
                continue;

            // Efferent coupling: types this type depends on
            var efferentDeps = solution.Dependencies
                .Where(d => d.Source.Equals(type.FullName, StringComparison.OrdinalIgnoreCase))
                .Select(d => d.Target)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (efferentDeps.Count > HighEfferentCouplingThreshold)
            {
                issues.Add(new ArchitecturalIssue
                {
                    Type = IssueType.HighCoupling,
                    Severity = IssueSeverity.Warning,
                    Description = $"High efferent coupling: {type.FullName} depends on {efferentDeps.Count} types " +
                                  $"(threshold: {HighEfferentCouplingThreshold})",
                    AffectedNodes = [type.FullName, .. efferentDeps.Take(5)],
                    Suggestion = "Reduce dependencies by introducing abstractions or splitting the class."
                });
            }

            // Cross-project tight coupling
            var crossProjectDeps = efferentDeps
                .Where(dep => typeProject.TryGetValue(dep, out var depProject) &&
                              !depProject.Equals(type.ProjectName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (crossProjectDeps.Count > CrossProjectCouplingThreshold)
            {
                issues.Add(new ArchitecturalIssue
                {
                    Type = IssueType.CrossProjectTightCoupling,
                    Severity = IssueSeverity.Warning,
                    Description = $"Cross-project tight coupling: {type.FullName} ({type.ProjectName}) " +
                                  $"depends on {crossProjectDeps.Count} types from other projects",
                    AffectedNodes = [type.FullName, .. crossProjectDeps.Take(5)],
                    Suggestion = "Consider using interfaces or shared contracts to reduce cross-project coupling."
                });
            }
        }

        _logger.LogDebug("CouplingDetector found {Count} issues", issues.Count);
        return issues;
    }
}
