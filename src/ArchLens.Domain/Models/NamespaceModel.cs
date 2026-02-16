namespace ArchLens.Domain.Models;

public sealed class NamespaceModel
{
    public string Name { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public List<TypeModel> Types { get; set; } = [];
}
