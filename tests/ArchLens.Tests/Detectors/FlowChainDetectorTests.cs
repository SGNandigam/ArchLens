using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using ArchLens.Infrastructure.Detectors;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ArchLens.Tests.Detectors;

public class FlowChainDetectorTests
{
    private readonly FlowChainDetector _detector = new(NullLogger<FlowChainDetector>.Instance);

    [Fact]
    public void DetectFlowChains_WithFullChain_DetectsControllerServiceRepo()
    {
        // Arrange
        var solution = CreateSolutionWithChain();

        // Act
        var chains = _detector.DetectFlowChains(solution);

        // Assert
        Assert.NotEmpty(chains);
        var chain = chains.First();
        Assert.Contains("Controller", chain.ControllerType);
        Assert.Contains("Service", chain.ServiceType!);
        Assert.Contains("Repository", chain.RepositoryType!);
    }

    [Fact]
    public void DetectFlowChains_WithNoControllers_ReturnsEmpty()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "MyProject",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "MyProject",
                            Types =
                            [
                                new TypeModel { Name = "Helper", FullName = "MyProject.Helper", Kind = TypeKind.Class }
                            ]
                        }
                    ]
                }
            ]
        };

        var chains = _detector.DetectFlowChains(solution);
        Assert.Empty(chains);
    }

    [Fact]
    public void DetectFlowChains_ControllerWithoutService_ReturnsEmpty()
    {
        var solution = new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "Api",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "Api",
                            Types =
                            [
                                new TypeModel
                                {
                                    Name = "OrderController",
                                    FullName = "Api.OrderController",
                                    Kind = TypeKind.Class,
                                    Attributes = ["ApiControllerAttribute"],
                                    Methods =
                                    [
                                        new MethodModel { Name = "Get", AccessModifier = AccessModifier.Public, Attributes = ["HttpGetAttribute"] }
                                    ]
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var chains = _detector.DetectFlowChains(solution);
        Assert.Empty(chains);
    }

    [Fact]
    public void IsController_WithControllerSuffix_ReturnsTrue()
    {
        var type = new TypeModel { Name = "OrderController", FullName = "Api.OrderController", Kind = TypeKind.Class };
        Assert.True(FlowChainDetector.IsController(type));
    }

    [Fact]
    public void IsService_WithServiceSuffix_ReturnsTrue()
    {
        var type = new TypeModel { Name = "OrderService", FullName = "App.OrderService", Kind = TypeKind.Class };
        Assert.True(FlowChainDetector.IsService(type));
    }

    [Fact]
    public void IsRepository_WithRepoSuffix_ReturnsTrue()
    {
        var type = new TypeModel { Name = "OrderRepository", FullName = "Data.OrderRepository", Kind = TypeKind.Class };
        Assert.True(FlowChainDetector.IsRepository(type));
    }

    private static SolutionModel CreateSolutionWithChain()
    {
        return new SolutionModel
        {
            Projects =
            [
                new ProjectModel
                {
                    Name = "Api",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "Api.Controllers",
                            Types =
                            [
                                new TypeModel
                                {
                                    Name = "OrderController",
                                    FullName = "Api.Controllers.OrderController",
                                    Kind = TypeKind.Class,
                                    Attributes = ["ApiControllerAttribute"],
                                    ConstructorParameters =
                                    [
                                        new ParameterModel { Name = "orderService", Type = "App.IOrderService" }
                                    ],
                                    Methods =
                                    [
                                        new MethodModel { Name = "GetOrders", AccessModifier = AccessModifier.Public, Attributes = ["HttpGetAttribute"] }
                                    ]
                                }
                            ]
                        }
                    ]
                },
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
                                    Name = "IOrderService",
                                    FullName = "App.IOrderService",
                                    Kind = TypeKind.Interface
                                },
                                new TypeModel
                                {
                                    Name = "OrderService",
                                    FullName = "App.OrderService",
                                    Kind = TypeKind.Class,
                                    ImplementedInterfaces = ["App.IOrderService"],
                                    ConstructorParameters =
                                    [
                                        new ParameterModel { Name = "repo", Type = "Data.IOrderRepository" }
                                    ]
                                }
                            ]
                        }
                    ]
                },
                new ProjectModel
                {
                    Name = "Data",
                    Namespaces =
                    [
                        new NamespaceModel
                        {
                            Name = "Data",
                            Types =
                            [
                                new TypeModel
                                {
                                    Name = "IOrderRepository",
                                    FullName = "Data.IOrderRepository",
                                    Kind = TypeKind.Interface
                                },
                                new TypeModel
                                {
                                    Name = "OrderRepository",
                                    FullName = "Data.OrderRepository",
                                    Kind = TypeKind.Class,
                                    ImplementedInterfaces = ["Data.IOrderRepository"]
                                }
                            ]
                        }
                    ]
                }
            ]
        };
    }
}
