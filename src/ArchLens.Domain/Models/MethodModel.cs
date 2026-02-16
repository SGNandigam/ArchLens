using ArchLens.Domain.Enums;

namespace ArchLens.Domain.Models;

public sealed class MethodModel
{
    public string Name { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string ReturnType { get; set; } = string.Empty;
    public List<ParameterModel> Parameters { get; set; } = [];
    public AccessModifier AccessModifier { get; set; }
    public bool IsStatic { get; set; }
    public bool IsAbstract { get; set; }
    public bool IsVirtual { get; set; }
    public bool IsOverride { get; set; }
    public bool IsAsync { get; set; }
    public List<string> Invocations { get; set; } = [];
    public List<string> Attributes { get; set; } = [];
    public string? FilePath { get; set; }
    public int LineNumber { get; set; }
}
