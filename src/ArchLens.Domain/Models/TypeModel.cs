using ArchLens.Domain.Enums;

namespace ArchLens.Domain.Models;

public sealed class TypeModel
{
    public string Name { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public TypeKind Kind { get; set; }
    public AccessModifier AccessModifier { get; set; }
    public string? BaseType { get; set; }
    public List<string> ImplementedInterfaces { get; set; } = [];
    public List<MethodModel> Methods { get; set; } = [];
    public List<PropertyModel> Properties { get; set; } = [];
    public List<FieldModel> Fields { get; set; } = [];
    public List<ParameterModel> ConstructorParameters { get; set; } = [];
    public List<string> Attributes { get; set; } = [];
    public bool IsAbstract { get; set; }
    public bool IsStatic { get; set; }
    public bool IsSealed { get; set; }
    public bool IsGeneric { get; set; }
    public string? FilePath { get; set; }
    public int LineNumber { get; set; }
    public TypeMetrics Metrics { get; set; } = new();
}
