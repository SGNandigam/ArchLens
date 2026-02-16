using ArchLens.Domain.Enums;

namespace ArchLens.Domain.Models;

public sealed class PropertyModel
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public AccessModifier AccessModifier { get; set; }
    public bool HasGetter { get; set; }
    public bool HasSetter { get; set; }
    public bool IsStatic { get; set; }
}
