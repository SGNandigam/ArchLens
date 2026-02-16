namespace ArchLens.Domain.Models;

public sealed class AnalysisResult
{
    public SolutionModel Solution { get; set; } = new();
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public TimeSpan Duration { get; set; }
    public string ToolVersion { get; set; } = "1.0.0";
}
