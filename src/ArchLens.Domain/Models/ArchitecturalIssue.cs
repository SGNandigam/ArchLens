using ArchLens.Domain.Enums;

namespace ArchLens.Domain.Models;

public sealed class ArchitecturalIssue
{
    public IssueType Type { get; set; }
    public IssueSeverity Severity { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<string> AffectedNodes { get; set; } = [];
    public string? Suggestion { get; set; }
}
