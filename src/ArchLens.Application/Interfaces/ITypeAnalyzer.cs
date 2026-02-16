using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Extracts type information from Roslyn symbols.
/// </summary>
public interface ITypeAnalyzer
{
    TypeModel Analyze(object namedTypeSymbol, object semanticModel);
}
