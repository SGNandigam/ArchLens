namespace ArchLens.Domain.Models;

public sealed class FlowStep
{
    public string TypeName { get; set; } = string.Empty;
    public string MethodName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty; // Controller, Service, Repository
    public int Order { get; set; }
}
