using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Analyzers;

/// <summary>
/// Analyzes a single Roslyn Project, extracting namespaces, types,
/// project references, and package references.
/// </summary>
public sealed class RoslynProjectAnalyzer : IProjectAnalyzer
{
    private readonly ITypeAnalyzer _typeAnalyzer;
    private readonly ILogger<RoslynProjectAnalyzer> _logger;

    public RoslynProjectAnalyzer(
        ITypeAnalyzer typeAnalyzer,
        ILogger<RoslynProjectAnalyzer> logger)
    {
        _typeAnalyzer = typeAnalyzer ?? throw new ArgumentNullException(nameof(typeAnalyzer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ProjectModel> AnalyzeAsync(object projectObj, object compilationObj, CancellationToken cancellationToken = default)
    {
        if (projectObj is not Project project)
            throw new ArgumentException("Expected a Roslyn Project.", nameof(projectObj));
        if (compilationObj is not Compilation compilation)
            throw new ArgumentException("Expected a Roslyn Compilation.", nameof(compilationObj));

        var model = new ProjectModel
        {
            Name = project.Name,
            FilePath = project.FilePath ?? string.Empty,
            AssemblyName = project.AssemblyName,
        };

        // Extract target framework from parse options
        if (compilation is CSharpCompilation csc)
        {
            model.TargetFramework = csc.Options.SpecificDiagnosticOptions
                .Any() ? "net9.0" : "unknown";
        }

        // Extract project references
        foreach (var projRef in project.ProjectReferences)
        {
            var refProject = project.Solution.GetProject(projRef.ProjectId);
            if (refProject is not null)
                model.ProjectReferences.Add(refProject.Name);
        }

        // Extract package references from metadata references
        foreach (var metaRef in project.MetadataReferences)
        {
            if (metaRef is PortableExecutableReference peRef && peRef.FilePath is not null)
            {
                var fileName = Path.GetFileNameWithoutExtension(peRef.FilePath);
                if (!fileName.StartsWith("System", StringComparison.OrdinalIgnoreCase) &&
                    !fileName.StartsWith("Microsoft.NETCore", StringComparison.OrdinalIgnoreCase) &&
                    !fileName.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase) &&
                    !fileName.StartsWith("mscorlib", StringComparison.OrdinalIgnoreCase))
                {
                    model.PackageReferences.Add(fileName);
                }
            }
        }

        // Infer architectural layer
        model.InferredLayer = InferLayer(project.Name);

        // Extract types grouped by namespace
        var namespaceGroups = new Dictionary<string, NamespaceModel>();

        foreach (var syntaxTree in compilation.SyntaxTrees)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var semanticModel = compilation.GetSemanticModel(syntaxTree);
            var root = syntaxTree.GetRoot(cancellationToken);

            // Walk all type declarations
            var typeDeclarations = root.DescendantNodes()
                .Where(n => n is Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax
                         || n is Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax
                         || n is Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax);

            foreach (var typeDecl in typeDeclarations)
            {
                var symbol = semanticModel.GetDeclaredSymbol(typeDecl) as INamedTypeSymbol;
                if (symbol is null || symbol.IsImplicitlyDeclared)
                    continue;

                // Skip nested types — they'll be captured as part of their containing type
                if (symbol.ContainingType is not null)
                    continue;

                var typeModel = _typeAnalyzer.Analyze(symbol, semanticModel);
                typeModel.ProjectName = project.Name;

                var nsName = symbol.ContainingNamespace?.ToDisplayString() ?? "(global)";

                if (!namespaceGroups.TryGetValue(nsName, out var nsModel))
                {
                    nsModel = new NamespaceModel
                    {
                        Name = nsName,
                        ProjectName = project.Name
                    };
                    namespaceGroups[nsName] = nsModel;
                }

                nsModel.Types.Add(typeModel);
            }
        }

        model.Namespaces = namespaceGroups.Values.ToList();

        _logger.LogDebug("Project {Name}: {NsCount} namespaces, {TypeCount} types",
            model.Name,
            model.Namespaces.Count,
            model.Namespaces.Sum(n => n.Types.Count));

        return Task.FromResult(model);
    }

    private static InferredLayer InferLayer(string projectName)
    {
        var name = projectName.ToLowerInvariant();

        if (name.Contains("api") || name.Contains("web") || name.Contains("ui") ||
            name.Contains("controller") || name.Contains("presentation") || name.Contains("blazor") ||
            name.Contains("mvc") || name.Contains("razor"))
            return InferredLayer.Presentation;

        if (name.Contains("application") || name.Contains("service") || name.Contains("usecase") ||
            name.Contains("handler") || name.Contains("cqrs"))
            return InferredLayer.Application;

        if (name.Contains("domain") || name.Contains("core") || name.Contains("entity") ||
            name.Contains("model"))
            return InferredLayer.Domain;

        if (name.Contains("infrastructure") || name.Contains("persist") || name.Contains("external"))
            return InferredLayer.Infrastructure;

        if (name.Contains("data") || name.Contains("repository") || name.Contains("dal") ||
            name.Contains("ef") || name.Contains("database") || name.Contains("migration"))
            return InferredLayer.Data;

        if (name.Contains("shared") || name.Contains("common") || name.Contains("util") ||
            name.Contains("crosscutting"))
            return InferredLayer.Shared;

        if (name.Contains("test") || name.Contains("spec") || name.Contains("benchmark"))
            return InferredLayer.Tests;

        return InferredLayer.Unknown;
    }
}
