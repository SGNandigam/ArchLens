using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Detects Controller → Service → Repository flow chains.
/// </summary>
public interface IFlowChainDetector
{
    List<FlowChain> DetectFlowChains(SolutionModel solution);
}
