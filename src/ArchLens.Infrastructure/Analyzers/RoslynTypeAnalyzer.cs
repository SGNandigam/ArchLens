using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Analyzers;

/// <summary>
/// Extracts detailed type information from Roslyn INamedTypeSymbol.
/// Uses Symbol API (not string parsing) for accuracy and performance.
/// </summary>
public sealed class RoslynTypeAnalyzer : ITypeAnalyzer
{
    private readonly IMethodAnalyzer _methodAnalyzer;
    private readonly ILogger<RoslynTypeAnalyzer> _logger;

    public RoslynTypeAnalyzer(
        IMethodAnalyzer methodAnalyzer,
        ILogger<RoslynTypeAnalyzer> logger)
    {
        _methodAnalyzer = methodAnalyzer ?? throw new ArgumentNullException(nameof(methodAnalyzer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public TypeModel Analyze(object namedTypeSymbolObj, object semanticModelObj)
    {
        if (namedTypeSymbolObj is not INamedTypeSymbol symbol)
            throw new ArgumentException("Expected INamedTypeSymbol.", nameof(namedTypeSymbolObj));
        if (semanticModelObj is not SemanticModel semanticModel)
            throw new ArgumentException("Expected SemanticModel.", nameof(semanticModelObj));

        var model = new TypeModel
        {
            Name = symbol.Name,
            FullName = symbol.ToDisplayString(),
            Namespace = symbol.ContainingNamespace?.ToDisplayString() ?? "(global)",
            Kind = MapTypeKind(symbol),
            AccessModifier = MapAccessibility(symbol.DeclaredAccessibility),
            BaseType = symbol.BaseType?.ToDisplayString(),
            IsAbstract = symbol.IsAbstract,
            IsStatic = symbol.IsStatic,
            IsSealed = symbol.IsSealed,
            IsGeneric = symbol.IsGenericType
        };

        // Implemented interfaces
        foreach (var iface in symbol.AllInterfaces)
        {
            model.ImplementedInterfaces.Add(iface.ToDisplayString());
        }

        // Attributes
        foreach (var attr in symbol.GetAttributes())
        {
            model.Attributes.Add(attr.AttributeClass?.Name ?? attr.ToString() ?? "Unknown");
        }

        // Source location
        var syntaxRef = symbol.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxRef is not null)
        {
            var lineSpan = syntaxRef.SyntaxTree.GetLineSpan(syntaxRef.Span);
            model.FilePath = syntaxRef.SyntaxTree.FilePath;
            model.LineNumber = lineSpan.StartLinePosition.Line + 1;
        }

        // Methods
        foreach (var member in symbol.GetMembers())
        {
            if (member is IMethodSymbol methodSymbol && !methodSymbol.IsImplicitlyDeclared)
            {
                // Skip property accessors, event accessors
                if (methodSymbol.MethodKind == MethodKind.PropertyGet ||
                    methodSymbol.MethodKind == MethodKind.PropertySet ||
                    methodSymbol.MethodKind == MethodKind.EventAdd ||
                    methodSymbol.MethodKind == MethodKind.EventRemove ||
                    methodSymbol.MethodKind == MethodKind.EventRaise)
                    continue;

                var methodModel = _methodAnalyzer.Analyze(methodSymbol, semanticModel);
                model.Methods.Add(methodModel);

                // Extract constructor parameters for DI detection
                if (methodSymbol.MethodKind == MethodKind.Constructor)
                {
                    foreach (var param in methodSymbol.Parameters)
                    {
                        model.ConstructorParameters.Add(new ParameterModel
                        {
                            Name = param.Name,
                            Type = param.Type.ToDisplayString(),
                            IsOptional = param.IsOptional
                        });
                    }
                }
            }
            else if (member is IPropertySymbol propSymbol && !propSymbol.IsImplicitlyDeclared)
            {
                model.Properties.Add(new PropertyModel
                {
                    Name = propSymbol.Name,
                    Type = propSymbol.Type.ToDisplayString(),
                    AccessModifier = MapAccessibility(propSymbol.DeclaredAccessibility),
                    HasGetter = propSymbol.GetMethod is not null,
                    HasSetter = propSymbol.SetMethod is not null,
                    IsStatic = propSymbol.IsStatic
                });
            }
            else if (member is IFieldSymbol fieldSymbol && !fieldSymbol.IsImplicitlyDeclared)
            {
                model.Fields.Add(new FieldModel
                {
                    Name = fieldSymbol.Name,
                    Type = fieldSymbol.Type.ToDisplayString(),
                    AccessModifier = MapAccessibility(fieldSymbol.DeclaredAccessibility),
                    IsStatic = fieldSymbol.IsStatic,
                    IsReadOnly = fieldSymbol.IsReadOnly
                });
            }
        }

        return model;
    }

    private static Domain.Enums.TypeKind MapTypeKind(INamedTypeSymbol symbol) => symbol.TypeKind switch
    {
        Microsoft.CodeAnalysis.TypeKind.Interface => Domain.Enums.TypeKind.Interface,
        Microsoft.CodeAnalysis.TypeKind.Struct => Domain.Enums.TypeKind.Struct,
        Microsoft.CodeAnalysis.TypeKind.Enum => Domain.Enums.TypeKind.Enum,
        Microsoft.CodeAnalysis.TypeKind.Delegate => Domain.Enums.TypeKind.Delegate,
        Microsoft.CodeAnalysis.TypeKind.Class when symbol.IsRecord => Domain.Enums.TypeKind.Record,
        _ => Domain.Enums.TypeKind.Class
    };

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
