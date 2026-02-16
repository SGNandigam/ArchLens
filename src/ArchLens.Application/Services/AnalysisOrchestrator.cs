using System.Diagnostics;
using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Application.Services;

/// <summary>
/// Orchestrates the full analysis pipeline:
/// 1. Analyze solution via Roslyn
/// 2. Build dependency graph
/// 3. Detect flow chains
/// 4. Run architectural detectors
/// 5. Compute metrics
/// 6. Generate reports
///
/// Supports dry-run mode (validate loading, skip analysis/reports).
/// Emits per-step timing and memory usage metrics.
/// </summary>
public sealed class AnalysisOrchestrator
{
    private readonly ISolutionAnalyzer _solutionAnalyzer;
    private readonly IDependencyGraphBuilder _graphBuilder;
    private readonly IFlowChainDetector _flowChainDetector;
    private readonly IEnumerable<IArchitecturalDetector> _detectors;
    private readonly IEnumerable<IReportGenerator> _reportGenerators;
    private readonly ILogger<AnalysisOrchestrator> _logger;

    public AnalysisOrchestrator(
        ISolutionAnalyzer solutionAnalyzer,
        IDependencyGraphBuilder graphBuilder,
        IFlowChainDetector flowChainDetector,
        IEnumerable<IArchitecturalDetector> detectors,
        IEnumerable<IReportGenerator> reportGenerators,
        ILogger<AnalysisOrchestrator> logger)
    {
        _solutionAnalyzer = solutionAnalyzer ?? throw new ArgumentNullException(nameof(solutionAnalyzer));
        _graphBuilder = graphBuilder ?? throw new ArgumentNullException(nameof(graphBuilder));
        _flowChainDetector = flowChainDetector ?? throw new ArgumentNullException(nameof(flowChainDetector));
        _detectors = detectors ?? throw new ArgumentNullException(nameof(detectors));
        _reportGenerators = reportGenerators ?? throw new ArgumentNullException(nameof(reportGenerators));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Per-step timing results for CLI display.
    /// </summary>
    public sealed class StepTiming
    {
        public string Step { get; init; } = "";
        public long ElapsedMs { get; init; }
        public double MemoryMB { get; init; }
    }

    /// <summary>
    /// Extended analysis result with per-step timing data.
    /// </summary>
    public sealed class AnalysisRunResult
    {
        public AnalysisResult Result { get; init; } = null!;
        public List<StepTiming> Timings { get; init; } = [];
    }

    public async Task<AnalysisResult> RunAsync(
        string solutionPath,
        string outputDirectory,
        OutputFormat format,
        CancellationToken cancellationToken = default,
        bool dryRun = false)
    {
        var totalStopwatch = Stopwatch.StartNew();
        var timings = new List<StepTiming>();

        _logger.LogInformation("Starting analysis of solution: {SolutionPath} (dryRun={DryRun})",
            solutionPath, dryRun);

        // Step 1: Analyze solution
        var stepSw = Stopwatch.StartNew();
        _logger.LogInformation("Step 1/6: Analyzing solution with Roslyn...");
        var solution = await _solutionAnalyzer.AnalyzeAsync(solutionPath, cancellationToken);
        stepSw.Stop();
        timings.Add(new StepTiming
        {
            Step = "Solution Loading & Analysis",
            ElapsedMs = stepSw.ElapsedMilliseconds,
            MemoryMB = GetMemoryMB()
        });
        _logger.LogInformation("Step 1 complete: {ProjectCount} projects, {TypeCount} types ({ElapsedMs}ms)",
            solution.Projects.Count,
            solution.Projects.SelectMany(p => p.Namespaces).SelectMany(n => n.Types).Count(),
            stepSw.ElapsedMilliseconds);

        if (dryRun)
        {
            _logger.LogInformation("Dry-run mode: skipping steps 2-6");
            totalStopwatch.Stop();

            var dryResult = new AnalysisResult
            {
                Solution = solution,
                Timestamp = DateTime.UtcNow,
                Duration = totalStopwatch.Elapsed
            };

            // Still compute basic metrics for display
            ComputeMetrics(solution);

            return dryResult;
        }

        // Step 2: Build dependency graph
        stepSw = Stopwatch.StartNew();
        _logger.LogInformation("Step 2/6: Building dependency graph...");
        solution.Dependencies = _graphBuilder.BuildDependencyGraph(solution);
        stepSw.Stop();
        timings.Add(new StepTiming
        {
            Step = "Dependency Graph",
            ElapsedMs = stepSw.ElapsedMilliseconds,
            MemoryMB = GetMemoryMB()
        });
        _logger.LogInformation("Step 2 complete: {EdgeCount} dependency edges ({ElapsedMs}ms)",
            solution.Dependencies.Count, stepSw.ElapsedMilliseconds);

        // Step 3: Detect flow chains
        stepSw = Stopwatch.StartNew();
        _logger.LogInformation("Step 3/6: Detecting flow chains...");
        solution.FlowChains = _flowChainDetector.DetectFlowChains(solution);
        stepSw.Stop();
        timings.Add(new StepTiming
        {
            Step = "Flow Chain Detection",
            ElapsedMs = stepSw.ElapsedMilliseconds,
            MemoryMB = GetMemoryMB()
        });
        _logger.LogInformation("Step 3 complete: {ChainCount} flow chains ({ElapsedMs}ms)",
            solution.FlowChains.Count, stepSw.ElapsedMilliseconds);

        // Step 4: Run architectural detectors
        stepSw = Stopwatch.StartNew();
        _logger.LogInformation("Step 4/6: Running architectural detectors...");
        foreach (var detector in _detectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var detectorSw = Stopwatch.StartNew();
            _logger.LogDebug("Running detector: {DetectorName}", detector.DetectorName);
            var issues = detector.Detect(solution);
            solution.Issues.AddRange(issues);
            detectorSw.Stop();
            _logger.LogInformation("Detector '{DetectorName}' found {IssueCount} issues ({ElapsedMs}ms)",
                detector.DetectorName, issues.Count, detectorSw.ElapsedMilliseconds);
        }
        stepSw.Stop();
        timings.Add(new StepTiming
        {
            Step = "Architectural Detection",
            ElapsedMs = stepSw.ElapsedMilliseconds,
            MemoryMB = GetMemoryMB()
        });

        // Step 5: Compute metrics
        stepSw = Stopwatch.StartNew();
        _logger.LogInformation("Step 5/6: Computing metrics...");
        ComputeMetrics(solution);
        stepSw.Stop();
        timings.Add(new StepTiming
        {
            Step = "Metrics Computation",
            ElapsedMs = stepSw.ElapsedMilliseconds,
            MemoryMB = GetMemoryMB()
        });

        // Step 6: Generate reports
        stepSw = Stopwatch.StartNew();
        _logger.LogInformation("Step 6/6: Generating reports...");
        Directory.CreateDirectory(outputDirectory);

        var result = new AnalysisResult
        {
            Solution = solution,
            Timestamp = DateTime.UtcNow,
            Duration = totalStopwatch.Elapsed
        };

        var generators = GetGeneratorsForFormat(format);
        foreach (var generator in generators)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var genSw = Stopwatch.StartNew();
            _logger.LogInformation("Generating {Format} report...", generator.Format);
            await generator.GenerateAsync(result, outputDirectory, cancellationToken);
            genSw.Stop();
            _logger.LogInformation("{Format} report generated in {ElapsedMs}ms",
                generator.Format, genSw.ElapsedMilliseconds);
        }
        stepSw.Stop();
        timings.Add(new StepTiming
        {
            Step = "Report Generation",
            ElapsedMs = stepSw.ElapsedMilliseconds,
            MemoryMB = GetMemoryMB()
        });

        totalStopwatch.Stop();
        result.Duration = totalStopwatch.Elapsed;

        // Log timing summary
        _logger.LogInformation("=== Performance Summary ===");
        foreach (var timing in timings)
        {
            _logger.LogInformation("  {Step}: {ElapsedMs}ms ({MemoryMB:F1} MB)",
                timing.Step, timing.ElapsedMs, timing.MemoryMB);
        }
        _logger.LogInformation("Total: {TotalMs}ms ({TotalMemory:F1} MB)",
            totalStopwatch.ElapsedMilliseconds, GetMemoryMB());

        _logger.LogInformation("Analysis complete in {Duration:F2}s. Output: {OutputDir}",
            totalStopwatch.Elapsed.TotalSeconds, outputDirectory);

        return result;
    }

    /// <summary>
    /// Extended run that returns timing data for CLI display.
    /// </summary>
    public async Task<AnalysisRunResult> RunWithTimingsAsync(
        string solutionPath,
        string outputDirectory,
        OutputFormat format,
        CancellationToken cancellationToken = default,
        bool dryRun = false)
    {
        var totalStopwatch = Stopwatch.StartNew();
        var timings = new List<StepTiming>();

        // Step 1
        var stepSw = Stopwatch.StartNew();
        var solution = await _solutionAnalyzer.AnalyzeAsync(solutionPath, cancellationToken);
        stepSw.Stop();
        timings.Add(new StepTiming { Step = "Solution Loading", ElapsedMs = stepSw.ElapsedMilliseconds, MemoryMB = GetMemoryMB() });

        if (dryRun)
        {
            ComputeMetrics(solution);
            totalStopwatch.Stop();
            return new AnalysisRunResult
            {
                Result = new AnalysisResult { Solution = solution, Timestamp = DateTime.UtcNow, Duration = totalStopwatch.Elapsed },
                Timings = timings
            };
        }

        // Step 2
        stepSw = Stopwatch.StartNew();
        solution.Dependencies = _graphBuilder.BuildDependencyGraph(solution);
        stepSw.Stop();
        timings.Add(new StepTiming { Step = "Dependency Graph", ElapsedMs = stepSw.ElapsedMilliseconds, MemoryMB = GetMemoryMB() });

        // Step 3
        stepSw = Stopwatch.StartNew();
        solution.FlowChains = _flowChainDetector.DetectFlowChains(solution);
        stepSw.Stop();
        timings.Add(new StepTiming { Step = "Flow Chains", ElapsedMs = stepSw.ElapsedMilliseconds, MemoryMB = GetMemoryMB() });

        // Step 4
        stepSw = Stopwatch.StartNew();
        foreach (var detector in _detectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            solution.Issues.AddRange(detector.Detect(solution));
        }
        stepSw.Stop();
        timings.Add(new StepTiming { Step = "Detectors", ElapsedMs = stepSw.ElapsedMilliseconds, MemoryMB = GetMemoryMB() });

        // Step 5
        stepSw = Stopwatch.StartNew();
        ComputeMetrics(solution);
        stepSw.Stop();
        timings.Add(new StepTiming { Step = "Metrics", ElapsedMs = stepSw.ElapsedMilliseconds, MemoryMB = GetMemoryMB() });

        // Step 6
        stepSw = Stopwatch.StartNew();
        Directory.CreateDirectory(outputDirectory);
        var result = new AnalysisResult { Solution = solution, Timestamp = DateTime.UtcNow, Duration = totalStopwatch.Elapsed };
        foreach (var generator in GetGeneratorsForFormat(format))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await generator.GenerateAsync(result, outputDirectory, cancellationToken);
        }
        stepSw.Stop();
        timings.Add(new StepTiming { Step = "Report Generation", ElapsedMs = stepSw.ElapsedMilliseconds, MemoryMB = GetMemoryMB() });

        totalStopwatch.Stop();
        result.Duration = totalStopwatch.Elapsed;

        return new AnalysisRunResult { Result = result, Timings = timings };
    }

    private IEnumerable<IReportGenerator> GetGeneratorsForFormat(OutputFormat format)
    {
        if (format == OutputFormat.All)
            return _reportGenerators;

        var formatName = format.ToString().ToLowerInvariant();
        var matched = _reportGenerators.Where(g =>
            g.Format.Equals(formatName, StringComparison.OrdinalIgnoreCase)).ToList();

        if (matched.Count == 0)
        {
            _logger.LogWarning("No report generator found for format: {Format}. Using all generators.", formatName);
            return _reportGenerators;
        }

        return matched;
    }

    private void ComputeMetrics(SolutionModel solution)
    {
        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .ToList();

        var metrics = solution.Metrics;
        metrics.TotalProjects = solution.Projects.Count;
        metrics.TotalNamespaces = solution.Projects.SelectMany(p => p.Namespaces).Count();
        metrics.TotalTypes = allTypes.Count;
        metrics.TotalMethods = allTypes.Sum(t => t.Methods.Count);
        metrics.TotalInterfaces = allTypes.Count(t => t.Kind == TypeKind.Interface);
        metrics.TotalClasses = allTypes.Count(t => t.Kind == TypeKind.Class);
        metrics.CircularDependencyCount = solution.Issues
            .Count(i => i.Type == IssueType.CircularDependency);
        metrics.LayerViolationCount = solution.Issues
            .Count(i => i.Type == IssueType.LayerViolation);
        metrics.GodClassCount = solution.Issues
            .Count(i => i.Type == IssueType.GodClass);
        metrics.HighCouplingCount = solution.Issues
            .Count(i => i.Type == IssueType.HighCoupling);
        metrics.UnusedServiceCount = solution.Issues
            .Count(i => i.Type == IssueType.UnusedService);
        metrics.FlowChainCount = solution.FlowChains.Count;

        // Compute fan-in/fan-out per type
        var typeMetricsList = new List<TypeMetrics>();
        foreach (var type in allTypes)
        {
            var fanOut = solution.Dependencies
                .Count(d => d.Source == type.FullName);
            var fanIn = solution.Dependencies
                .Count(d => d.Target == type.FullName);

            var tm = new TypeMetrics
            {
                TypeName = type.FullName,
                ProjectName = type.ProjectName,
                FanIn = fanIn,
                FanOut = fanOut,
                MethodCount = type.Methods.Count,
                PropertyCount = type.Properties.Count,
                DependencyCount = fanOut,
                InstabilityIndex = (fanIn + fanOut) > 0
                    ? (double)fanOut / (fanIn + fanOut)
                    : 0.0,
                AbstractnessIndex = type.IsAbstract || type.Kind == TypeKind.Interface ? 1.0 : 0.0
            };

            type.Metrics = tm;
            typeMetricsList.Add(tm);
        }

        metrics.TypeMetrics = typeMetricsList;

        if (typeMetricsList.Count > 0)
        {
            metrics.MaxFanIn = typeMetricsList.Max(t => t.FanIn);
            metrics.MaxFanOut = typeMetricsList.Max(t => t.FanOut);
            metrics.AverageFanIn = typeMetricsList.Average(t => t.FanIn);
            metrics.AverageFanOut = typeMetricsList.Average(t => t.FanOut);
        }
    }

    private static double GetMemoryMB() => GC.GetTotalMemory(false) / (1024.0 * 1024.0);
}
