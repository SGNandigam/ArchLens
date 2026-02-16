using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Detectors;

/// <summary>
/// Detects layer violations based on inferred architectural layering.
/// Allowed dependency direction: Presentation → Application → Domain ← Infrastructure/Data.
/// Shared can be referenced by any layer.
/// </summary>
public sealed class LayerViolationDetector : IArchitecturalDetector
{
    private readonly ILogger<LayerViolationDetector> _logger;

    // Defines the allowed dependency directions.
    // A layer can depend on layers with equal or lower rank.
    // Exception: Infrastructure/Data can depend on Domain (dependency inversion).
    private static readonly Dictionary<InferredLayer, int> LayerRanks = new()
    {
        [InferredLayer.Presentation] = 4,
        [InferredLayer.Application] = 3,
        [InferredLayer.Domain] = 1,
        [InferredLayer.Infrastructure] = 2,
        [InferredLayer.Data] = 2,
        [InferredLayer.Shared] = 0,
        [InferredLayer.Tests] = 5,
        [InferredLayer.Unknown] = -1,
    };

    // Explicit forbidden edges (source layer should NOT reference target layer)
    private static readonly HashSet<(InferredLayer, InferredLayer)> ForbiddenDeps = new()
    {
        (InferredLayer.Domain, InferredLayer.Presentation),
        (InferredLayer.Domain, InferredLayer.Application),
        (InferredLayer.Domain, InferredLayer.Infrastructure),
        (InferredLayer.Domain, InferredLayer.Data),
        (InferredLayer.Application, InferredLayer.Presentation),
        (InferredLayer.Infrastructure, InferredLayer.Presentation),
        (InferredLayer.Data, InferredLayer.Presentation),
    };

    public LayerViolationDetector(ILogger<LayerViolationDetector> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string DetectorName => "LayerViolationDetector";

    public List<ArchitecturalIssue> Detect(SolutionModel solution)
    {
        var issues = new List<ArchitecturalIssue>();

        var projectLayers = solution.Projects.ToDictionary(
            p => p.Name,
            p => p.InferredLayer,
            StringComparer.OrdinalIgnoreCase);

        foreach (var project in solution.Projects)
        {
            if (project.InferredLayer is InferredLayer.Unknown or InferredLayer.Tests or InferredLayer.Shared)
                continue;

            foreach (var refName in project.ProjectReferences)
            {
                if (!projectLayers.TryGetValue(refName, out var targetLayer))
                    continue;

                if (targetLayer is InferredLayer.Unknown or InferredLayer.Shared)
                    continue;

                if (ForbiddenDeps.Contains((project.InferredLayer, targetLayer)))
                {
                    issues.Add(new ArchitecturalIssue
                    {
                        Type = IssueType.LayerViolation,
                        Severity = IssueSeverity.Warning,
                        Description = $"Layer violation: {project.Name} ({project.InferredLayer}) " +
                                      $"references {refName} ({targetLayer})",
                        AffectedNodes = [project.Name, refName],
                        Suggestion = $"The {project.InferredLayer} layer should not depend on " +
                                     $"the {targetLayer} layer. Consider using dependency inversion."
                    });
                }
            }
        }

        _logger.LogDebug("LayerViolationDetector found {Count} issues", issues.Count);
        return issues;
    }
}
