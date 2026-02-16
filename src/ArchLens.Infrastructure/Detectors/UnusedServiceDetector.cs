using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Detectors;

/// <summary>
/// Detects services (interfaces) that are defined but never injected
/// or referenced by any other type's constructor or field.
/// </summary>
public sealed class UnusedServiceDetector : IArchitecturalDetector
{
    private readonly ILogger<UnusedServiceDetector> _logger;

    public UnusedServiceDetector(ILogger<UnusedServiceDetector> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string DetectorName => "UnusedServiceDetector";

    public List<ArchitecturalIssue> Detect(SolutionModel solution)
    {
        var issues = new List<ArchitecturalIssue>();

        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .ToList();

        // Find all interfaces that follow service naming patterns
        var serviceInterfaces = allTypes
            .Where(t => t.Kind == TypeKind.Interface && IsServiceInterface(t.Name))
            .ToList();

        // Find all types that are injected via constructor
        var injectedTypes = allTypes
            .SelectMany(t => t.ConstructorParameters)
            .Select(p => p.Type)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Find all types referenced in fields
        var fieldTypes = allTypes
            .SelectMany(t => t.Fields)
            .Select(f => f.Type)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Find all types that have implementations
        var implementedInterfaces = allTypes
            .SelectMany(t => t.ImplementedInterfaces)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var svcInterface in serviceInterfaces)
        {
            var isInjected = injectedTypes.Contains(svcInterface.FullName);
            var isUsedAsField = fieldTypes.Contains(svcInterface.FullName);
            var hasImplementation = implementedInterfaces.Contains(svcInterface.FullName)
                                 || allTypes.Any(t => t.ImplementedInterfaces
                                     .Any(i => i.Equals(svcInterface.FullName, StringComparison.OrdinalIgnoreCase)));

            // Also check if it's referenced in any dependency edge
            var isReferenced = solution.Dependencies
                .Any(d => d.Target.Equals(svcInterface.FullName, StringComparison.OrdinalIgnoreCase));

            if (!isInjected && !isUsedAsField && !isReferenced && hasImplementation)
            {
                issues.Add(new ArchitecturalIssue
                {
                    Type = IssueType.UnusedService,
                    Severity = IssueSeverity.Info,
                    Description = $"Unused service: {svcInterface.FullName} has implementations but is never injected or referenced",
                    AffectedNodes = [svcInterface.FullName],
                    Suggestion = "Consider removing this interface if it's no longer needed, " +
                                 "or register it in the DI container."
                });
            }
        }

        _logger.LogDebug("UnusedServiceDetector found {Count} issues", issues.Count);
        return issues;
    }

    private static bool IsServiceInterface(string name)
    {
        if (!name.StartsWith('I') || name.Length < 2 || !char.IsUpper(name[1]))
            return false;

        var suffixes = new[] { "Service", "Repository", "Handler", "Manager", "Provider",
                               "Factory", "Strategy", "Validator", "Processor", "Client" };

        return suffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));
    }
}
