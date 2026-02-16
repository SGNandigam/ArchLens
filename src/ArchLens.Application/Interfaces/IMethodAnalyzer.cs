using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Extracts method information including invocation graph.
/// </summary>
public interface IMethodAnalyzer
{
    MethodModel Analyze(object methodSymbol, object semanticModel);
}
