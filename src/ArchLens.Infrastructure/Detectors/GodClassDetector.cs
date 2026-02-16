using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Detectors;

/// <summary>
/// Detects god classes based on fan-in/fan-out metrics.
/// A god class is one that has too many dependencies (fan-out > threshold)
/// or too many dependents (fan-in > threshold), indicating excessive responsibility.
/// </summary>
public sealed class GodClassDetector : IArchitecturalDetector
{
    private readonly ILogger<GodClassDetector> _logger;

    // Configurable thresholds
    private const int MaxFanOut = 15;
    private const int MaxFanIn = 20;
    private const int MaxMethodCount = 30;
    private const int MaxPropertyCount = 25;

    public GodClassDetector(ILogger<GodClassDetector> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string DetectorName => "GodClassDetector";

    public List<ArchitecturalIssue> Detect(SolutionModel solution)
    {
        var issues = new List<ArchitecturalIssue>();

        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .Where(t => t.Kind == TypeKind.Class)
            .ToList();

        foreach (var type in allTypes)
        {
            var reasons = new List<string>();

            // Fan-out: how many types this class depends on
            var fanOut = solution.Dependencies
                .Count(d => d.Source == type.FullName);

            // Fan-in: how many types depend on this class
            var fanIn = solution.Dependencies
                .Count(d => d.Target == type.FullName);

            if (fanOut > MaxFanOut)
                reasons.Add($"high fan-out ({fanOut} > {MaxFanOut})");

            if (fanIn > MaxFanIn)
                reasons.Add($"high fan-in ({fanIn} > {MaxFanIn})");

            if (type.Methods.Count > MaxMethodCount)
                reasons.Add($"too many methods ({type.Methods.Count} > {MaxMethodCount})");

            if (type.Properties.Count > MaxPropertyCount)
                reasons.Add($"too many properties ({type.Properties.Count} > {MaxPropertyCount})");

            if (reasons.Count >= 2 || (reasons.Count == 1 && (fanOut > MaxFanOut * 2 || fanIn > MaxFanIn * 2)))
            {
                issues.Add(new ArchitecturalIssue
                {
                    Type = IssueType.GodClass,
                    Severity = reasons.Count >= 3 ? IssueSeverity.Error : IssueSeverity.Warning,
                    Description = $"Potential god class: {type.FullName} — {string.Join(", ", reasons)}",
                    AffectedNodes = [type.FullName],
                    Suggestion = "Consider applying the Single Responsibility Principle. " +
                                 "Extract cohesive groups of methods into separate classes or services."
                });
            }
        }

        _logger.LogDebug("GodClassDetector found {Count} issues", issues.Count);
        return issues;
    }
}
