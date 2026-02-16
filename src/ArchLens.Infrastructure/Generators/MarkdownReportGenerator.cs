using System.Text;
using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Generators;

/// <summary>
/// Generates architecture-report.md — a human-readable Markdown report
/// with sections for projects, metrics, issues, flow chains, and type details.
/// </summary>
public sealed class MarkdownReportGenerator : IReportGenerator
{
    private readonly ILogger<MarkdownReportGenerator> _logger;

    public MarkdownReportGenerator(ILogger<MarkdownReportGenerator> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string Format => "markdown";

    public async Task GenerateAsync(AnalysisResult result, string outputDirectory, CancellationToken cancellationToken = default)
    {
        var filePath = Path.Combine(outputDirectory, "architecture-report.md");
        _logger.LogInformation("Generating Markdown report: {Path}", filePath);

        var sb = new StringBuilder();
        var sol = result.Solution;

        // Header
        sb.AppendLine($"# 🔍 ArchLens — Architecture Report");
        sb.AppendLine();
        sb.AppendLine($"**Solution:** {sol.Name}");
        sb.AppendLine($"**Analyzed at:** {sol.AnalyzedAt:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"**Duration:** {result.Duration.TotalSeconds:F2}s");
        sb.AppendLine($"**Tool Version:** {result.ToolVersion}");
        sb.AppendLine();

        // Summary Metrics
        sb.AppendLine("## 📊 Summary Metrics");
        sb.AppendLine();
        sb.AppendLine("| Metric | Value |");
        sb.AppendLine("|--------|-------|");
        sb.AppendLine($"| Projects | {sol.Metrics.TotalProjects} |");
        sb.AppendLine($"| Namespaces | {sol.Metrics.TotalNamespaces} |");
        sb.AppendLine($"| Types | {sol.Metrics.TotalTypes} |");
        sb.AppendLine($"| Classes | {sol.Metrics.TotalClasses} |");
        sb.AppendLine($"| Interfaces | {sol.Metrics.TotalInterfaces} |");
        sb.AppendLine($"| Methods | {sol.Metrics.TotalMethods} |");
        sb.AppendLine($"| Dependency Edges | {sol.Dependencies.Count} |");
        sb.AppendLine($"| Flow Chains | {sol.Metrics.FlowChainCount} |");
        sb.AppendLine($"| Max Fan-In | {sol.Metrics.MaxFanIn:F0} |");
        sb.AppendLine($"| Max Fan-Out | {sol.Metrics.MaxFanOut:F0} |");
        sb.AppendLine($"| Avg Fan-In | {sol.Metrics.AverageFanIn:F1} |");
        sb.AppendLine($"| Avg Fan-Out | {sol.Metrics.AverageFanOut:F1} |");
        sb.AppendLine();

        // Projects
        sb.AppendLine("## 📁 Projects");
        sb.AppendLine();
        foreach (var project in sol.Projects.OrderBy(p => p.Name))
        {
            var typeCount = project.Namespaces.Sum(n => n.Types.Count);
            sb.AppendLine($"### {project.Name}");
            sb.AppendLine();
            sb.AppendLine($"- **Layer:** {project.InferredLayer}");
            sb.AppendLine($"- **Namespaces:** {project.Namespaces.Count}");
            sb.AppendLine($"- **Types:** {typeCount}");
            sb.AppendLine($"- **References:** {string.Join(", ", project.ProjectReferences)}");
            sb.AppendLine();
        }

        // Architectural Issues
        if (sol.Issues.Count > 0)
        {
            sb.AppendLine("## ⚠️ Architectural Issues");
            sb.AppendLine();

            var groupedIssues = sol.Issues
                .GroupBy(i => i.Type)
                .OrderByDescending(g => g.Max(i => i.Severity));

            foreach (var group in groupedIssues)
            {
                sb.AppendLine($"### {FormatIssueType(group.Key)} ({group.Count()})");
                sb.AppendLine();

                foreach (var issue in group.OrderByDescending(i => i.Severity))
                {
                    var icon = issue.Severity switch
                    {
                        IssueSeverity.Critical => "🔴",
                        IssueSeverity.Error => "🟠",
                        IssueSeverity.Warning => "🟡",
                        _ => "🔵"
                    };

                    sb.AppendLine($"- {icon} **[{issue.Severity}]** {issue.Description}");

                    if (!string.IsNullOrEmpty(issue.Suggestion))
                        sb.AppendLine($"  - 💡 *{issue.Suggestion}*");
                }
                sb.AppendLine();
            }
        }
        else
        {
            sb.AppendLine("## ✅ No Architectural Issues Detected");
            sb.AppendLine();
        }

        // Flow Chains
        if (sol.FlowChains.Count > 0)
        {
            sb.AppendLine("## 🔗 Flow Chains");
            sb.AppendLine();
            sb.AppendLine("| Controller | Service | Repository | Endpoint | HTTP |");
            sb.AppendLine("|------------|---------|------------|----------|------|");

            foreach (var chain in sol.FlowChains)
            {
                var controller = GetShortName(chain.ControllerType);
                var service = GetShortName(chain.ServiceType ?? "—");
                var repo = GetShortName(chain.RepositoryType ?? "—");
                sb.AppendLine($"| {controller} | {service} | {repo} | {chain.Endpoint} | {chain.HttpMethod} |");
            }
            sb.AppendLine();
        }

        // Top Types by Fan-Out
        var topFanOut = sol.Metrics.TypeMetrics
            .OrderByDescending(t => t.FanOut)
            .Take(10)
            .ToList();

        if (topFanOut.Count > 0)
        {
            sb.AppendLine("## 📈 Top 10 Types by Fan-Out (Dependencies)");
            sb.AppendLine();
            sb.AppendLine("| Type | Project | Fan-Out | Fan-In | Methods | Instability |");
            sb.AppendLine("|------|---------|---------|--------|---------|-------------|");

            foreach (var tm in topFanOut)
            {
                sb.AppendLine($"| {GetShortName(tm.TypeName)} | {tm.ProjectName} | {tm.FanOut} | {tm.FanIn} | {tm.MethodCount} | {tm.InstabilityIndex:F2} |");
            }
            sb.AppendLine();
        }

        // Dependency Summary
        sb.AppendLine("## 🔗 Dependency Summary");
        sb.AppendLine();
        var depGroups = sol.Dependencies
            .GroupBy(d => d.Type)
            .OrderByDescending(g => g.Count());

        sb.AppendLine("| Type | Count |");
        sb.AppendLine("|------|-------|");
        foreach (var group in depGroups)
        {
            sb.AppendLine($"| {group.Key} | {group.Count()} |");
        }
        sb.AppendLine();

        sb.AppendLine("---");
        sb.AppendLine($"*Generated by ArchLens v{result.ToolVersion}*");

        await File.WriteAllTextAsync(filePath, sb.ToString(), cancellationToken);
        _logger.LogInformation("Markdown report generated: {Path}", filePath);
    }

    private static string GetShortName(string fullName)
    {
        var lastDot = fullName.LastIndexOf('.');
        return lastDot >= 0 ? fullName[(lastDot + 1)..] : fullName;
    }

    private static string FormatIssueType(IssueType type) => type switch
    {
        IssueType.CircularDependency => "Circular Dependencies",
        IssueType.LayerViolation => "Layer Violations",
        IssueType.GodClass => "God Classes",
        IssueType.HighCoupling => "High Coupling Hotspots",
        IssueType.UnusedService => "Unused Services",
        IssueType.CrossProjectTightCoupling => "Cross-Project Tight Coupling",
        _ => type.ToString()
    };
}
