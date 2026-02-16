namespace ArchLens.Domain.Models;

public sealed class ParameterModel
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public bool IsOptional { get; set; }
}
