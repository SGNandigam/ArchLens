namespace ArchLens.Domain.Models;

public sealed class FlowChain
{
    public string ControllerType { get; set; } = string.Empty;
    public string? ServiceType { get; set; }
    public string? RepositoryType { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public List<FlowStep> Steps { get; set; } = [];
}
