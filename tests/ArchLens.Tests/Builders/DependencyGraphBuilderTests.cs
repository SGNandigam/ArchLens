using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using ArchLens.Infrastructure.Builders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ArchLens.Tests.Builders;

public class DependencyGraphBuilderTests
{
    private readonly DependencyGraphBuilder _builder = new(NullLogger<DependencyGraphBuilder>.Instance);

    [Fact]
    public void BuildDependencyGraph_WithProjectReferences_CreatesEdges()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "Api",
                    ProjectReferences = ["Application", "Domain"]
                },
                new ProjectModel { Name = "Application", ProjectReferences = ["Domain"] },
                new ProjectModel { Name = "Domain" }
            ]
        };

        var edges = _builder.BuildDependencyGraph(solution);

        Assert.Equal(3, edges.Count);
        Assert.All(edges, e => Assert.Equal(DependencyType.ProjectReference, e.Type));
        Assert.Contains(edges, e => e.Source == "Api" && e.Target == "Application");
        Assert.Contains(edges, e => e.Source == "Api" && e.Target == "Domain");
        Assert.Contains(edges, e => e.Source == "Application" && e.Target == "Domain");
    }

    [Fact]
    public void BuildDependencyGraph_WithInheritance_CreatesEdges()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "Domain",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "Domain",
                            Types =
                            [
                                new TypeModel
                                {
                                    Name = "BaseEntity",
                                    FullName = "Domain.BaseEntity",
                                    Kind = TypeKind.Class
                                },
                                new TypeModel
                                {
                                    Name = "User",
                                    FullName = "Domain.User",
                                    Kind = TypeKind.Class,
                                    BaseType = "Domain.BaseEntity"
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var edges = _builder.BuildDependencyGraph(solution);

        Assert.Contains(edges, e =>
            e.Source == "Domain.User" &&
            e.Target == "Domain.BaseEntity" &&
            e.Type == DependencyType.Inheritance);
    }

    [Fact]
    public void BuildDependencyGraph_WithConstructorInjection_CreatesEdges()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "App",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "App",
                            Types =
                            [
                                new TypeModel
                                {
                                    Name = "IService",
                                    FullName = "App.IService",
                                    Kind = TypeKind.Interface
                                },
                                new TypeModel
                                {
                                    Name = "Consumer",
                                    FullName = "App.Consumer",
                                    Kind = TypeKind.Class,
                                    ConstructorParameters =
                                    [
                                        new ParameterModel { Name = "service", Type = "App.IService" }
                                    ]
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var edges = _builder.BuildDependencyGraph(solution);

        Assert.Contains(edges, e =>
            e.Source == "App.Consumer" &&
            e.Target == "App.IService" &&
            e.Type == DependencyType.ConstructorInjection);
    }

    [Fact]
    public void BuildDependencyGraph_WithInterfaceImplementation_CreatesEdges()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "App",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "App",
                            Types =
                            [
                                new TypeModel
                                {
                                    Name = "IService",
                                    FullName = "App.IService",
                                    Kind = TypeKind.Interface
                                },
                                new TypeModel
                                {
                                    Name = "ServiceImpl",
                                    FullName = "App.ServiceImpl",
                                    Kind = TypeKind.Class,
                                    ImplementedInterfaces = ["App.IService"]
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var edges = _builder.BuildDependencyGraph(solution);

        Assert.Contains(edges, e =>
            e.Source == "App.ServiceImpl" &&
            e.Target == "App.IService" &&
            e.Type == DependencyType.InterfaceImplementation);
    }

    [Fact]
    public void BuildDependencyGraph_DeduplicatesEdges()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "App",
                    ProjectReferences = ["Domain", "Domain"] // Duplicate
                },
                new ProjectModel { Name = "Domain" }
            ]
        };

        var edges = _builder.BuildDependencyGraph(solution);
        var projectRefEdges = edges.Where(e => e.Type == DependencyType.ProjectReference).ToList();

        Assert.Single(projectRefEdges);
    }
}
