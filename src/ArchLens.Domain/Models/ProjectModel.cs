using ArchLens.Domain.Enums;

namespace ArchLens.Domain.Models;

public sealed class ProjectModel
{
    public string Name { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string AssemblyName { get; set; } = string.Empty;
    public string TargetFramework { get; set; } = string.Empty;
    public List<NamespaceModel> Namespaces { get; set; } = [];
    public List<string> ProjectReferences { get; set; } = [];
    public List<string> PackageReferences { get; set; } = [];
    public InferredLayer InferredLayer { get; set; } = InferredLayer.Unknown;
}
