using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using ArchLens.Infrastructure.Detectors;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ArchLens.Tests.Detectors;

public class CircularDependencyDetectorTests
{
    private readonly CircularDependencyDetector _detector = new(NullLogger<CircularDependencyDetector>.Instance);

    [Fact]
    public void Detect_WithProjectCycle_FindsCycle()
    {
        // Arrange: A → B → C → A
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "ProjectA",
                    ProjectReferences = ["ProjectB"]
                },
                new ProjectModel
                {
                    Name = "ProjectB",
                    ProjectReferences = ["ProjectC"]
                },
                new ProjectModel
                {
                    Name = "ProjectC",
                    ProjectReferences = ["ProjectA"]
                }
            ]
        };

        // Act
        var issues = _detector.Detect(solution);

        // Assert
        Assert.NotEmpty(issues);
        Assert.Contains(issues, i => i.Type == IssueType.CircularDependency);
        Assert.Contains(issues, i => i.Description.Contains("ProjectA") || i.Description.Contains("ProjectB"));
    }

    [Fact]
    public void Detect_WithNoCycle_FindsNoIssues()
    {
        // Arrange: A → B → C (no cycle)
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "ProjectA",
                    ProjectReferences = ["ProjectB"]
                },
                new ProjectModel
                {
                    Name = "ProjectB",
                    ProjectReferences = ["ProjectC"]
                },
                new ProjectModel
                {
                    Name = "ProjectC",
                    ProjectReferences = []
                }
            ]
        };

        // Act
        var issues = _detector.Detect(solution);

        // Assert — no circular dependency at project level
        var projectCycleIssues = issues
            .Where(i => i.Type == IssueType.CircularDependency &&
                        i.Severity == IssueSeverity.Error)
            .ToList();
        Assert.Empty(projectCycleIssues);
    }

    [Fact]
    public void Detect_WithSelfReference_DetectsCycle()
    {
        // Arrange: A → A
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "ProjectA",
                    ProjectReferences = ["ProjectA"]
                }
            ]
        };

        // Act
        var issues = _detector.Detect(solution);

        // Assert
        Assert.NotEmpty(issues);
    }

    [Fact]
    public void FindCycles_WithLinearGraph_ReturnsEmpty()
    {
        var graph = CircularDependencyDetector.BuildAdjacencyList(
            ["A", "B", "C"],
            [("A", "B"), ("B", "C")]);

        var cycles = CircularDependencyDetector.FindCycles(graph);
        Assert.Empty(cycles);
    }

    [Fact]
    public void FindCycles_WithTriangleCycle_FindsCycle()
    {
        var graph = CircularDependencyDetector.BuildAdjacencyList(
            ["A", "B", "C"],
            [("A", "B"), ("B", "C"), ("C", "A")]);

        var cycles = CircularDependencyDetector.FindCycles(graph);
        Assert.NotEmpty(cycles);
        Assert.Contains(cycles, c => c.Count >= 2);
    }
}
