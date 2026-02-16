using System.Diagnostics;
using ArchLens.Application.Interfaces;
using ArchLens.Domain.Models;
using ArchLens.Infrastructure.Platform;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Analyzers;

/// <summary>
/// Analyzes .NET solutions using Roslyn MSBuildWorkspace.
/// Features:
/// - macOS-specific SDK resolution via MacOsSdkResolver
/// - Per-step Stopwatch timing
/// - Memory usage logging (GC.GetTotalMemory)
/// - Graceful handling of compilation errors, unsupported TFMs, missing workloads
/// - Workspace diagnostic categorization and logging
/// - Parallel project compilation with SemaphoreSlim
/// </summary>
public sealed class RoslynSolutionAnalyzer : ISolutionAnalyzer
{
    private readonly IProjectAnalyzer _projectAnalyzer;
    private readonly ILogger<RoslynSolutionAnalyzer> _logger;
    private static bool _msbuildRegistered;
    private static readonly object RegistrationLock = new();

    public RoslynSolutionAnalyzer(
        IProjectAnalyzer projectAnalyzer,
        ILogger<RoslynSolutionAnalyzer> logger)
    {
        _projectAnalyzer = projectAnalyzer ?? throw new ArgumentNullException(nameof(projectAnalyzer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<SolutionModel> AnalyzeAsync(string solutionPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(solutionPath))
            throw new ArgumentException("Solution path cannot be empty.", nameof(solutionPath));

        var totalStopwatch = Stopwatch.StartNew();
        LogMemory("Analysis start");

        // Resolve the solution file
        var resolvedPath = ResolveSolutionPath(solutionPath);
        _logger.LogInformation("Resolved solution path: {Path}", resolvedPath);

        // Ensure MSBuild is registered exactly once with macOS compatibility
        EnsureMSBuildRegistered();
        LogMemory("After MSBuild registration");

        var solutionModel = new SolutionModel
        {
            Name = Path.GetFileNameWithoutExtension(resolvedPath),
            FilePath = resolvedPath,
            AnalyzedAt = DateTime.UtcNow
        };

        // Create workspace with SDK-style project properties
        var workspaceProps = MacOsSdkResolver.GetWorkspaceProperties();
        using var workspace = MSBuildWorkspace.Create(workspaceProps);

        // Diagnostic collection for post-load analysis
        var diagnosticErrors = new List<string>();
        var diagnosticWarnings = new List<string>();

        workspace.WorkspaceFailed += (_, args) =>
        {
            var msg = args.Diagnostic.Message;

            if (args.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
            {
                // Categorize known macOS/SDK failures
                if (msg.Contains("workload", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Missing workload detected (non-fatal): {Message}", msg);
                    diagnosticWarnings.Add($"[WORKLOAD] {msg}");
                }
                else if (msg.Contains("target framework", StringComparison.OrdinalIgnoreCase) ||
                         msg.Contains("netcoreapp", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("TFM compatibility issue (non-fatal): {Message}", msg);
                    diagnosticWarnings.Add($"[TFM] {msg}");
                }
                else if (msg.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                         msg.Contains("could not be resolved", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Resolution failure (non-fatal): {Message}", msg);
                    diagnosticWarnings.Add($"[RESOLVE] {msg}");
                }
                else
                {
                    _logger.LogWarning("Workspace failure: {Message}", msg);
                    diagnosticErrors.Add(msg);
                }
            }
            else
            {
                _logger.LogDebug("Workspace diagnostic: {Message}", msg);
            }
        };

        // PHASE 1: Open Solution
        var openStopwatch = Stopwatch.StartNew();
        _logger.LogInformation("Opening solution: {Path}", resolvedPath);

        Solution solution;
        try
        {
            solution = await workspace.OpenSolutionAsync(resolvedPath, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to open solution. {DiagInfo}",
                MacOsSdkResolver.GetDiagnosticInfo());

            if (ex.Message.Contains("MSB", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"MSBuild failed to load solution.\n" +
                    $"TROUBLESHOOTING:\n" +
                    $"  1. Run: dotnet restore \"{resolvedPath}\"\n" +
                    $"  2. Run: dotnet build \"{resolvedPath}\"\n" +
                    $"  3. Ensure DOTNET_ROOT is set: export DOTNET_ROOT=/usr/local/share/dotnet\n" +
                    $"  4. Check SDK: dotnet --list-sdks\n" +
                    $"Original error: {ex.Message}", ex);
            }

            throw;
        }

        openStopwatch.Stop();
        _logger.LogInformation("Solution opened in {ElapsedMs}ms", openStopwatch.ElapsedMilliseconds);
        LogMemory("After opening solution");

        if (diagnosticErrors.Count > 0)
        {
            _logger.LogWarning("Solution loaded with {ErrorCount} workspace errors and {WarnCount} warnings",
                diagnosticErrors.Count, diagnosticWarnings.Count);
        }

        var projects = solution.Projects.ToList();
        _logger.LogInformation("Solution contains {Count} project(s)", projects.Count);

        if (projects.Count == 0)
        {
            _logger.LogWarning("No loadable projects found. The solution may only contain unsupported project types.");
            return solutionModel;
        }

        // PHASE 2: Compile and analyze projects with controlled parallelism
        var compileStopwatch = Stopwatch.StartNew();
        var semaphore = new SemaphoreSlim(Math.Max(1, Environment.ProcessorCount / 2));
        var projectResults = new List<(string Name, ProjectModel? Model, long ElapsedMs, string? Error)>();

        var tasks = projects.Select(async project =>
        {
            await semaphore.WaitAsync(cancellationToken);
            var projectSw = Stopwatch.StartNew();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogInformation("Compiling project: {ProjectName} (Language: {Language})",
                    project.Name, project.Language);

                // Validate project language
                if (project.Language != LanguageNames.CSharp)
                {
                    _logger.LogWarning("Skipping non-C# project: {ProjectName} (Language: {Language})",
                        project.Name, project.Language);
                    return (Name: project.Name, Model: (ProjectModel?)null, ElapsedMs: projectSw.ElapsedMilliseconds,
                        Error: $"Unsupported language: {project.Language}");
                }

                var compilation = await project.GetCompilationAsync(cancellationToken);
                if (compilation is null)
                {
                    _logger.LogWarning("Could not compile project: {ProjectName}", project.Name);
                    return (Name: project.Name, Model: (ProjectModel?)null, ElapsedMs: projectSw.ElapsedMilliseconds,
                        Error: "Compilation returned null");
                }

                // Report compilation diagnostics
                var errors = compilation.GetDiagnostics(cancellationToken)
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .ToList();

                if (errors.Count > 0)
                {
                    _logger.LogWarning(
                        "Project {ProjectName} has {ErrorCount} compilation error(s) — analysis will continue with best-effort",
                        project.Name, errors.Count);

                    // Log first 5 errors for debugging
                    foreach (var err in errors.Take(5))
                    {
                        _logger.LogDebug("  Compile error: {Id} {Message} at {Location}",
                            err.Id, err.GetMessage(), err.Location.GetLineSpan());
                    }

                    if (errors.Count > 5)
                        _logger.LogDebug("  ... and {More} more errors", errors.Count - 5);
                }

                var model = await _projectAnalyzer.AnalyzeAsync(project, compilation, cancellationToken);
                projectSw.Stop();

                _logger.LogInformation("Project {ProjectName} analyzed in {ElapsedMs}ms — " +
                    "{NamespaceCount} namespaces, {TypeCount} types",
                    project.Name, projectSw.ElapsedMilliseconds,
                    model.Namespaces.Count,
                    model.Namespaces.Sum(n => n.Types.Count));

                return (Name: project.Name, Model: (ProjectModel?)model, ElapsedMs: projectSw.ElapsedMilliseconds, Error: (string?)null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                projectSw.Stop();
                _logger.LogError(ex, "Error analyzing project: {ProjectName} ({ElapsedMs}ms)",
                    project.Name, projectSw.ElapsedMilliseconds);
                return (Name: project.Name, Model: (ProjectModel?)null, ElapsedMs: projectSw.ElapsedMilliseconds, Error: ex.Message);
            }
            finally
            {
                semaphore.Release();
            }
        });

        var results = await Task.WhenAll(tasks);
        compileStopwatch.Stop();
        LogMemory("After project compilation");

        // Aggregate results
        foreach (var (name, model, elapsedMs, error) in results)
        {
            if (model is not null)
            {
                solutionModel.Projects.Add(model);
            }
            else
            {
                _logger.LogWarning("Project {ProjectName} excluded: {Reason}", name, error ?? "Unknown");
            }
        }

        // Build type lookup for cross-referencing
        foreach (var project in solutionModel.Projects)
        {
            foreach (var ns in project.Namespaces)
            {
                foreach (var type in ns.Types)
                {
                    solutionModel.TypeLookup[type.FullName] = type;
                }
            }
        }

        totalStopwatch.Stop();
        LogMemory("Analysis complete");

        _logger.LogInformation(
            "Solution analysis complete in {TotalMs}ms (open: {OpenMs}ms, compile: {CompileMs}ms) — " +
            "{ProjectCount} project(s), {TypeCount} type(s)",
            totalStopwatch.ElapsedMilliseconds,
            openStopwatch.ElapsedMilliseconds,
            compileStopwatch.ElapsedMilliseconds,
            solutionModel.Projects.Count,
            solutionModel.TypeLookup.Count);

        // Log per-project timing summary
        var timingTable = results
            .OrderByDescending(r => r.ElapsedMs)
            .Select(r => $"  {r.Name}: {r.ElapsedMs}ms {(r.Error is not null ? $"[FAILED: {r.Error[..Math.Min(80, r.Error.Length)]}]" : "[OK]")}")
            .ToList();
        _logger.LogInformation("Per-project timing:\n{Timing}", string.Join("\n", timingTable));

        return solutionModel;
    }

    /// <summary>
    /// Validates a solution can be loaded without performing full analysis.
    /// Used by the --dry-run CLI option.
    /// </summary>
    public async Task<DryRunResult> DryRunAsync(string solutionPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(solutionPath))
            throw new ArgumentException("Solution path cannot be empty.", nameof(solutionPath));

        var sw = Stopwatch.StartNew();
        var result = new DryRunResult();

        // Step 1: Resolve path
        try
        {
            result.ResolvedPath = ResolveSolutionPath(solutionPath);
            result.PathValid = true;
            _logger.LogInformation("✅ Solution path resolved: {Path}", result.ResolvedPath);
        }
        catch (Exception ex)
        {
            result.PathValid = false;
            result.Errors.Add($"Path resolution failed: {ex.Message}");
            _logger.LogError("❌ Solution path invalid: {Error}", ex.Message);
            return result;
        }

        // Step 2: MSBuild registration
        try
        {
            EnsureMSBuildRegistered();
            result.MsBuildRegistered = true;
            _logger.LogInformation("✅ MSBuild registered successfully");
        }
        catch (Exception ex)
        {
            result.MsBuildRegistered = false;
            result.Errors.Add($"MSBuild registration failed: {ex.Message}");
            _logger.LogError("❌ MSBuild registration failed: {Error}", ex.Message);
            return result;
        }

        // Step 3: Open solution
        var workspaceProps = MacOsSdkResolver.GetWorkspaceProperties();
        using var workspace = MSBuildWorkspace.Create(workspaceProps);

        workspace.WorkspaceFailed += (_, args) =>
        {
            if (args.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
                result.Warnings.Add(args.Diagnostic.Message);
        };

        try
        {
            var solution = await workspace.OpenSolutionAsync(result.ResolvedPath,
                cancellationToken: cancellationToken);
            result.SolutionLoaded = true;
            result.ProjectCount = solution.Projects.Count();
            result.ProjectNames = solution.Projects.Select(p => p.Name).ToList();
            _logger.LogInformation("✅ Solution loaded: {Count} project(s)", result.ProjectCount);

            foreach (var project in solution.Projects)
            {
                _logger.LogInformation("  📦 {Name} ({Language}) — {DocumentCount} documents",
                    project.Name, project.Language, project.Documents.Count());

                // Attempt compilation
                try
                {
                    var compilation = await project.GetCompilationAsync(cancellationToken);
                    if (compilation is not null)
                    {
                        var errors = compilation.GetDiagnostics(cancellationToken)
                            .Count(d => d.Severity == DiagnosticSeverity.Error);
                        result.CompilationResults[project.Name] = errors == 0
                            ? "OK"
                            : $"{errors} error(s) (will analyze with best-effort)";
                        _logger.LogInformation("  ✅ {Name} compilation: {Errors} error(s)",
                            project.Name, errors);
                    }
                    else
                    {
                        result.CompilationResults[project.Name] = "Compilation returned null";
                        _logger.LogWarning("  ⚠️ {Name}: compilation returned null", project.Name);
                    }
                }
                catch (Exception ex)
                {
                    result.CompilationResults[project.Name] = $"Failed: {ex.Message}";
                    _logger.LogWarning("  ❌ {Name}: compilation failed: {Error}", project.Name, ex.Message);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result.SolutionLoaded = false;
            result.Errors.Add($"Solution load failed: {ex.Message}");
            _logger.LogError("❌ Solution load failed: {Error}", ex.Message);
        }

        sw.Stop();
        result.ElapsedMs = sw.ElapsedMilliseconds;
        result.MemoryMB = GC.GetTotalMemory(false) / (1024.0 * 1024.0);

        _logger.LogInformation("Dry-run complete in {ElapsedMs}ms, memory: {MemoryMB:F1} MB",
            result.ElapsedMs, result.MemoryMB);

        return result;
    }

    private static string ResolveSolutionPath(string path)
    {
        var fullPath = Path.GetFullPath(path);

        // If it's a directory, look for a .sln file
        if (Directory.Exists(fullPath))
        {
            var slnFiles = Directory.GetFiles(fullPath, "*.sln", SearchOption.TopDirectoryOnly);
            return slnFiles.Length switch
            {
                0 => throw new FileNotFoundException($"No .sln file found in directory: {fullPath}"),
                1 => slnFiles[0],
                _ => throw new InvalidOperationException(
                    $"Multiple .sln files found in {fullPath}. Please specify the exact .sln file path. " +
                    $"Found: {string.Join(", ", slnFiles.Select(Path.GetFileName))}")
            };
        }

        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Solution file not found: {fullPath}");

        if (!fullPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"File is not a .sln file: {fullPath}");

        return fullPath;
    }

    private void EnsureMSBuildRegistered()
    {
        if (_msbuildRegistered) return;

        lock (RegistrationLock)
        {
            if (_msbuildRegistered) return;

            // macOS environment setup BEFORE querying instances
            MacOsSdkResolver.EnsureEnvironment(_logger);

            var instance = MacOsSdkResolver.ResolveAndValidateInstance(_logger);

            MSBuildLocator.RegisterInstance(instance);
            _msbuildRegistered = true;

            _logger.LogInformation("MSBuild registered: SDK {Version} at {Path}",
                instance.Version, instance.MSBuildPath);
        }
    }

    private void LogMemory(string phase)
    {
        var memoryMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
        _logger.LogDebug("[MEMORY] {Phase}: {MemoryMB:F1} MB", phase, memoryMb);
    }
}

/// <summary>
/// Result of a dry-run validation (solution loading without analysis).
/// </summary>
public sealed class DryRunResult
{
    public string? ResolvedPath { get; set; }
    public bool PathValid { get; set; }
    public bool MsBuildRegistered { get; set; }
    public bool SolutionLoaded { get; set; }
    public int ProjectCount { get; set; }
    public List<string> ProjectNames { get; set; } = [];
    public Dictionary<string, string> CompilationResults { get; set; } = new();
    public List<string> Errors { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public long ElapsedMs { get; set; }
    public double MemoryMB { get; set; }

    public bool IsSuccess => PathValid && MsBuildRegistered && SolutionLoaded && Errors.Count == 0;
}
