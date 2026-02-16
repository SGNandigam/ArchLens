using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Detectors;

/// <summary>
/// Pattern-based detection of Controller → Service → Repository flow chains.
/// Uses naming conventions and constructor injection analysis to trace call chains.
/// </summary>
public sealed class FlowChainDetector : IFlowChainDetector
{
    private readonly ILogger<FlowChainDetector> _logger;

    public FlowChainDetector(ILogger<FlowChainDetector> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public List<FlowChain> DetectFlowChains(SolutionModel solution)
    {
        var chains = new List<FlowChain>();

        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .ToList();

        var controllers = allTypes.Where(IsController).ToList();
        var services = allTypes.Where(IsService).ToList();
        var repositories = allTypes.Where(IsRepository).ToList();

        // Build a lookup from interface name to implementations
        var interfaceToImpl = new Dictionary<string, List<TypeModel>>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in allTypes)
        {
            foreach (var iface in type.ImplementedInterfaces)
            {
                if (!interfaceToImpl.ContainsKey(iface))
                    interfaceToImpl[iface] = [];
                interfaceToImpl[iface].Add(type);
            }
        }

        foreach (var controller in controllers)
        {
            // Find services injected into this controller
            var injectedServices = FindInjectedTypes(controller, services, interfaceToImpl);

            foreach (var service in injectedServices)
            {
                // Find repositories injected into this service
                var injectedRepos = FindInjectedTypes(service, repositories, interfaceToImpl);

                // Extract endpoints from the controller
                var endpoints = controller.Methods
                    .Where(m => m.Attributes.Any(a =>
                        a.Contains("HttpGet") || a.Contains("HttpPost") ||
                        a.Contains("HttpPut") || a.Contains("HttpDelete") ||
                        a.Contains("HttpPatch") || a.Contains("Route")))
                    .ToList();

                if (endpoints.Count == 0)
                {
                    // If no explicit HTTP attributes, use all public methods
                    endpoints = controller.Methods
                        .Where(m => m.AccessModifier == AccessModifier.Public &&
                                    m.Name != ".ctor" && !m.IsStatic)
                        .ToList();
                }

                foreach (var endpoint in endpoints)
                {
                    var httpMethod = DetectHttpMethod(endpoint);

                    if (injectedRepos.Count > 0)
                    {
                        foreach (var repo in injectedRepos)
                        {
                            chains.Add(new FlowChain
                            {
                                ControllerType = controller.FullName,
                                ServiceType = service.FullName,
                                RepositoryType = repo.FullName,
                                Endpoint = endpoint.Name,
                                HttpMethod = httpMethod,
                                Steps =
                                [
                                    new FlowStep { TypeName = controller.FullName, MethodName = endpoint.Name, Role = "Controller", Order = 1 },
                                    new FlowStep { TypeName = service.FullName, MethodName = "(service call)", Role = "Service", Order = 2 },
                                    new FlowStep { TypeName = repo.FullName, MethodName = "(data access)", Role = "Repository", Order = 3 }
                                ]
                            });
                        }
                    }
                    else
                    {
                        // Controller → Service (no repository detected)
                        chains.Add(new FlowChain
                        {
                            ControllerType = controller.FullName,
                            ServiceType = service.FullName,
                            Endpoint = endpoint.Name,
                            HttpMethod = httpMethod,
                            Steps =
                            [
                                new FlowStep { TypeName = controller.FullName, MethodName = endpoint.Name, Role = "Controller", Order = 1 },
                                new FlowStep { TypeName = service.FullName, MethodName = "(service call)", Role = "Service", Order = 2 }
                            ]
                        });
                    }
                }
            }
        }

        _logger.LogDebug("FlowChainDetector detected {Count} flow chains", chains.Count);
        return chains;
    }

    private static List<TypeModel> FindInjectedTypes(
        TypeModel sourceType,
        List<TypeModel> candidateTypes,
        Dictionary<string, List<TypeModel>> interfaceToImpl)
    {
        var result = new List<TypeModel>();

        foreach (var param in sourceType.ConstructorParameters)
        {
            // Direct type match
            var directMatch = candidateTypes
                .FirstOrDefault(t => t.FullName.Equals(param.Type, StringComparison.OrdinalIgnoreCase));
            if (directMatch is not null)
            {
                result.Add(directMatch);
                continue;
            }

            // Interface-based match: find implementations of the injected interface
            if (interfaceToImpl.TryGetValue(param.Type, out var implementations))
            {
                foreach (var impl in implementations)
                {
                    if (candidateTypes.Any(c =>
                        c.FullName.Equals(impl.FullName, StringComparison.OrdinalIgnoreCase)))
                    {
                        result.Add(impl);
                    }
                }
            }
        }

        return result;
    }

    public static bool IsController(TypeModel type)
    {
        if (type.Kind != TypeKind.Class) return false;

        return type.Name.EndsWith("Controller", StringComparison.OrdinalIgnoreCase) ||
               type.BaseType?.Contains("Controller") == true ||
               type.Attributes.Any(a =>
                   a.Contains("ApiController") || a.Contains("Controller"));
    }

    public static bool IsService(TypeModel type)
    {
        if (type.Kind != TypeKind.Class) return false;

        return type.Name.EndsWith("Service", StringComparison.OrdinalIgnoreCase) ||
               type.Name.EndsWith("Handler", StringComparison.OrdinalIgnoreCase) ||
               type.Name.EndsWith("Manager", StringComparison.OrdinalIgnoreCase) ||
               type.Name.EndsWith("Processor", StringComparison.OrdinalIgnoreCase) ||
               type.ImplementedInterfaces.Any(i =>
                   i.Contains("Service") || i.Contains("Handler"));
    }

    public static bool IsRepository(TypeModel type)
    {
        if (type.Kind != TypeKind.Class) return false;

        return type.Name.EndsWith("Repository", StringComparison.OrdinalIgnoreCase) ||
               type.Name.EndsWith("Dao", StringComparison.OrdinalIgnoreCase) ||
               type.Name.EndsWith("Store", StringComparison.OrdinalIgnoreCase) ||
               type.BaseType?.Contains("DbContext") == true ||
               type.ImplementedInterfaces.Any(i => i.Contains("Repository"));
    }

    private static string DetectHttpMethod(MethodModel method)
    {
        foreach (var attr in method.Attributes)
        {
            if (attr.Contains("HttpGet")) return "GET";
            if (attr.Contains("HttpPost")) return "POST";
            if (attr.Contains("HttpPut")) return "PUT";
            if (attr.Contains("HttpDelete")) return "DELETE";
            if (attr.Contains("HttpPatch")) return "PATCH";
        }
        return "GET"; // Default assumption
    }
}
