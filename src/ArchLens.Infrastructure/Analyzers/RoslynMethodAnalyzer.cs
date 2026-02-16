using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Analyzers;

/// <summary>
/// Extracts method information including the invocation graph
/// by walking the method's syntax tree and resolving symbols.
/// </summary>
public sealed class RoslynMethodAnalyzer : IMethodAnalyzer
{
    private readonly ILogger<RoslynMethodAnalyzer> _logger;

    public RoslynMethodAnalyzer(ILogger<RoslynMethodAnalyzer> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public MethodModel Analyze(object methodSymbolObj, object semanticModelObj)
    {
        if (methodSymbolObj is not IMethodSymbol symbol)
            throw new ArgumentException("Expected IMethodSymbol.", nameof(methodSymbolObj));
        if (semanticModelObj is not SemanticModel semanticModel)
            throw new ArgumentException("Expected SemanticModel.", nameof(semanticModelObj));

        var model = new MethodModel
        {
            Name = symbol.Name,
            FullName = symbol.ToDisplayString(),
            ReturnType = symbol.ReturnType.ToDisplayString(),
            AccessModifier = MapAccessibility(symbol.DeclaredAccessibility),
            IsStatic = symbol.IsStatic,
            IsAbstract = symbol.IsAbstract,
            IsVirtual = symbol.IsVirtual,
            IsOverride = symbol.IsOverride,
            IsAsync = symbol.IsAsync
        };

        // Parameters
        foreach (var param in symbol.Parameters)
        {
            model.Parameters.Add(new ParameterModel
            {
                Name = param.Name,
                Type = param.Type.ToDisplayString(),
                IsOptional = param.IsOptional
            });
        }

        // Attributes
        foreach (var attr in symbol.GetAttributes())
        {
            model.Attributes.Add(attr.AttributeClass?.Name ?? "Unknown");
        }

        // Source location
        var syntaxRef = symbol.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxRef is not null)
        {
            var lineSpan = syntaxRef.SyntaxTree.GetLineSpan(syntaxRef.Span);
            model.FilePath = syntaxRef.SyntaxTree.FilePath;
            model.LineNumber = lineSpan.StartLinePosition.Line + 1;

            // Extract invocations from the method body
            try
            {
                var syntaxNode = syntaxRef.GetSyntax();
                var invocations = syntaxNode.DescendantNodes()
                    .OfType<InvocationExpressionSyntax>();

                foreach (var invocation in invocations)
                {
                    var invokedSymbol = semanticModel.GetSymbolInfo(invocation).Symbol;
                    if (invokedSymbol is IMethodSymbol invokedMethod)
                    {
                        var containingType = invokedMethod.ContainingType?.ToDisplayString() ?? "";
                        var fullInvocation = $"{containingType}.{invokedMethod.Name}";
                        model.Invocations.Add(fullInvocation);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not extract invocations for method: {Method}", model.FullName);
            }
        }

        return model;
    }

    private static AccessModifier MapAccessibility(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => AccessModifier.Public,
        Accessibility.Internal => AccessModifier.Internal,
        Accessibility.Protected => AccessModifier.Protected,
        Accessibility.Private => AccessModifier.Private,
        Accessibility.ProtectedOrInternal => AccessModifier.ProtectedInternal,
        Accessibility.ProtectedAndInternal => AccessModifier.PrivateProtected,
        _ => AccessModifier.Private
    };
}
