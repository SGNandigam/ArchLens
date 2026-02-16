using System.Diagnostics;
using ArchLens.Application.Services;
using ArchLens.Domain.Enums;
using ArchLens.Infrastructure.Analyzers;
using ArchLens.Infrastructure.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spectre.Console;
using System.CommandLine;
using System.CommandLine.NamingConventionBinder;

namespace ArchLens.Cli.Commands;

/// <summary>
/// The 'analyze' command: archlens analyze &lt;path&gt;
/// Options:
///   --format json|html|markdown|all
///   --output dir
///   --verbose
///   --dry-run
/// </summary>
public static class AnalyzeCommand
{
    public static Command Create()
    {
        var pathArg = new Argument<string>(
            "path",
            "Path to the .NET solution file or directory containing a .sln file");

        var formatOption = new Option<string>(
            aliases: ["--format", "-f"],
            getDefaultValue: () => "all",
            description: "Output format: json, html, markdown, or all");

        var outputOption = new Option<string>(
            aliases: ["--output", "-o"],
            getDefaultValue: () => "./archlens-output",
            description: "Output directory for generated reports");

        var verboseOption = new Option<bool>(
            aliases: ["--verbose", "-v"],
            getDefaultValue: () => false,
            description: "Enable verbose logging");

        var dryRunOption = new Option<bool>(
            "--dry-run",
            getDefaultValue: () => false,
            description: "Validate solution loading without running full analysis");

        var command = new Command("analyze", "Analyze a .NET solution and generate architecture reports")
        {
            pathArg,
            formatOption,
            outputOption,
            verboseOption,
            dryRunOption
        };

        command.Handler = CommandHandler.Create<string, string, string, bool, bool>(RunAsync);
        return command;
    }

    private static async Task<int> RunAsync(string path, string format, string output, bool verbose, bool dryRun)
    {
        var totalSw = Stopwatch.StartNew();

        try
        {
            // Banner
            AnsiConsole.Write(new FigletText("ArchLens").Color(Color.DodgerBlue1));
            AnsiConsole.MarkupLine("[grey]Architectural Reverse Engineering for .NET[/]");
            AnsiConsole.WriteLine();

            // Environment info
            AnsiConsole.MarkupLine($"[grey]Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}[/]");
            AnsiConsole.MarkupLine($"[grey]OS: {System.Runtime.InteropServices.RuntimeInformation.OSDescription}[/]");
            AnsiConsole.MarkupLine($"[grey]Arch: {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}[/]");
            AnsiConsole.WriteLine();

            var outputFormat = ParseFormat(format);
            var logLevel = verbose ? LogLevel.Debug : LogLevel.Warning;

            using var serviceProvider = Program.BuildServiceProvider(logLevel);

            var outputDir = Path.GetFullPath(output);

            AnsiConsole.MarkupLine($"[blue]Solution:[/]  {path}");
            AnsiConsole.MarkupLine($"[blue]Format:[/]    {outputFormat}");
            AnsiConsole.MarkupLine($"[blue]Output:[/]    {outputDir}");
            if (dryRun) AnsiConsole.MarkupLine("[yellow]Mode:[/]      DRY-RUN (validate only)");
            AnsiConsole.WriteLine();

            if (dryRun)
            {
                return await RunDryRunAsync(serviceProvider, path);
            }

            return await RunFullAnalysisAsync(serviceProvider, path, outputDir, outputFormat, totalSw);
        }
        catch (FileNotFoundException ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
        catch (InvalidOperationException ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");

            // Provide macOS-specific troubleshooting
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                System.Runtime.InteropServices.OSPlatform.OSX))
            {
                AnsiConsole.WriteLine();
                AnsiConsole.Write(new Rule("[yellow]macOS Troubleshooting[/]").RuleStyle("grey"));
                AnsiConsole.MarkupLine("[grey]1. Verify SDK:[/] dotnet --list-sdks");
                AnsiConsole.MarkupLine("[grey]2. Set DOTNET_ROOT:[/] export DOTNET_ROOT=/usr/local/share/dotnet");
                AnsiConsole.MarkupLine("[grey]3. Restore solution:[/] dotnet restore <solution.sln>");
                AnsiConsole.MarkupLine("[grey]4. Build first:[/] dotnet build <solution.sln>");
                AnsiConsole.MarkupLine("[grey]5. ARM Mac:[/] Ensure arm64 SDK variant is installed");
                AnsiConsole.WriteLine();
                AnsiConsole.MarkupLine($"[grey]{Markup.Escape(MacOsSdkResolver.GetDiagnosticInfo())}[/]");
            }

            return 1;
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteException(ex, ExceptionFormats.ShortenPaths);
            return 1;
        }
    }

    private static async Task<int> RunDryRunAsync(ServiceProvider serviceProvider, string path)
    {
        var analyzer = serviceProvider.GetRequiredService<RoslynSolutionAnalyzer>();

        var result = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("yellow"))
            .StartAsync("Validating solution (dry-run)...", async _ =>
                await analyzer.DryRunAsync(path, CancellationToken.None));

        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Rule("[yellow]Dry-Run Results[/]").RuleStyle("grey"));
        AnsiConsole.WriteLine();

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey)
            .AddColumn("[blue]Check[/]")
            .AddColumn("[white]Result[/]");

        table.AddRow("Path Valid", result.PathValid ? "[green]✅ Yes[/]" : "[red]❌ No[/]");
        table.AddRow("Resolved Path", result.ResolvedPath ?? "[red]N/A[/]");
        table.AddRow("MSBuild Registered", result.MsBuildRegistered ? "[green]✅ Yes[/]" : "[red]❌ No[/]");
        table.AddRow("Solution Loaded", result.SolutionLoaded ? "[green]✅ Yes[/]" : "[red]❌ No[/]");
        table.AddRow("Projects Found", result.ProjectCount.ToString());
        table.AddRow("Duration", $"{result.ElapsedMs}ms");
        table.AddRow("Memory", $"{result.MemoryMB:F1} MB");

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();

        // Project details
        if (result.ProjectNames.Count > 0)
        {
            AnsiConsole.Write(new Rule("[blue]Projects[/]").RuleStyle("grey"));
            AnsiConsole.WriteLine();

            var projTable = new Table()
                .Border(TableBorder.Simple)
                .AddColumn("[blue]Project[/]")
                .AddColumn("[white]Compilation[/]");

            foreach (var name in result.ProjectNames)
            {
                var compilationResult = result.CompilationResults.GetValueOrDefault(name, "Not tested");
                var icon = compilationResult == "OK" ? "[green]✅[/]" : "[yellow]⚠️[/]";
                projTable.AddRow(name, $"{icon} {Markup.Escape(compilationResult)}");
            }

            AnsiConsole.Write(projTable);
            AnsiConsole.WriteLine();
        }

        // Warnings
        if (result.Warnings.Count > 0)
        {
            AnsiConsole.Write(new Rule("[yellow]Warnings[/]").RuleStyle("grey"));
            foreach (var warn in result.Warnings.Take(10))
            {
                AnsiConsole.MarkupLine($"  [yellow]⚠️[/] {Markup.Escape(warn[..Math.Min(120, warn.Length)])}");
            }
            if (result.Warnings.Count > 10)
                AnsiConsole.MarkupLine($"  ... and {result.Warnings.Count - 10} more");
            AnsiConsole.WriteLine();
        }

        // Errors
        if (result.Errors.Count > 0)
        {
            AnsiConsole.Write(new Rule("[red]Errors[/]").RuleStyle("grey"));
            foreach (var err in result.Errors)
            {
                AnsiConsole.MarkupLine($"  [red]❌[/] {Markup.Escape(err)}");
            }
            AnsiConsole.WriteLine();
        }

        if (result.IsSuccess)
        {
            AnsiConsole.MarkupLine("[green]✅ Dry-run passed! Solution is ready for full analysis.[/]");
            return 0;
        }
        else
        {
            AnsiConsole.MarkupLine("[red]❌ Dry-run failed. Fix the issues above before running full analysis.[/]");
            return 1;
        }
    }

    private static async Task<int> RunFullAnalysisAsync(
        ServiceProvider serviceProvider,
        string path,
        string outputDir,
        OutputFormat outputFormat,
        Stopwatch totalSw)
    {
        var orchestrator = serviceProvider.GetRequiredService<AnalysisOrchestrator>();

        var runResult = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("dodgerblue1"))
            .StartAsync("Analyzing solution...", async ctx =>
            {
                ctx.Status("Loading solution with Roslyn...");
                return await orchestrator.RunWithTimingsAsync(
                    path, outputDir, outputFormat, CancellationToken.None);
            });

        totalSw.Stop();
        var result = runResult.Result;

        // Display results
        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Rule("[green]Analysis Complete[/]").RuleStyle("grey"));
        AnsiConsole.WriteLine();

        // Metrics table
        var metricsTable = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey)
            .AddColumn("[blue]Metric[/]")
            .AddColumn("[white]Value[/]");

        var sol = result.Solution;
        metricsTable.AddRow("Projects", sol.Metrics.TotalProjects.ToString());
        metricsTable.AddRow("Namespaces", sol.Metrics.TotalNamespaces.ToString());
        metricsTable.AddRow("Types", sol.Metrics.TotalTypes.ToString());
        metricsTable.AddRow("Methods", sol.Metrics.TotalMethods.ToString());
        metricsTable.AddRow("Dependencies", sol.Dependencies.Count.ToString());
        metricsTable.AddRow("Flow Chains", sol.FlowChains.Count.ToString());
        metricsTable.AddRow("Issues", sol.Issues.Count.ToString());
        metricsTable.AddRow("Duration", $"{result.Duration.TotalSeconds:F2}s");
        metricsTable.AddRow("Memory", $"{GC.GetTotalMemory(false) / (1024.0 * 1024.0):F1} MB");

        AnsiConsole.Write(metricsTable);
        AnsiConsole.WriteLine();

        // Performance timing table
        if (runResult.Timings.Count > 0)
        {
            AnsiConsole.Write(new Rule("[blue]Performance Breakdown[/]").RuleStyle("grey"));
            AnsiConsole.WriteLine();

            var perfTable = new Table()
                .Border(TableBorder.Simple)
                .AddColumn("[blue]Step[/]")
                .AddColumn(new TableColumn("[white]Duration[/]").RightAligned())
                .AddColumn(new TableColumn("[grey]Memory[/]").RightAligned());

            foreach (var timing in runResult.Timings)
            {
                perfTable.AddRow(
                    timing.Step,
                    $"{timing.ElapsedMs}ms",
                    $"{timing.MemoryMB:F1} MB");
            }

            perfTable.AddRow(
                "[bold]Total[/]",
                $"[bold]{result.Duration.TotalMilliseconds:F0}ms[/]",
                $"[bold]{GC.GetTotalMemory(false) / (1024.0 * 1024.0):F1} MB[/]");

            AnsiConsole.Write(perfTable);
            AnsiConsole.WriteLine();
        }

        // Issues summary
        if (sol.Issues.Count > 0)
        {
            AnsiConsole.Write(new Rule("[yellow]Issues Found[/]").RuleStyle("grey"));
            AnsiConsole.WriteLine();

            var issueGroups = sol.Issues
                .GroupBy(i => i.Type)
                .OrderByDescending(g => g.Count());

            foreach (var group in issueGroups)
            {
                var icon = group.First().Severity switch
                {
                    IssueSeverity.Critical => "🔴",
                    IssueSeverity.Error => "🟠",
                    IssueSeverity.Warning => "🟡",
                    _ => "🔵"
                };
                AnsiConsole.MarkupLine($"  {icon} [bold]{group.Key}[/]: {group.Count()}");
            }
            AnsiConsole.WriteLine();
        }
        else
        {
            AnsiConsole.MarkupLine("[green]✅ No architectural issues detected![/]");
            AnsiConsole.WriteLine();
        }

        AnsiConsole.MarkupLine($"[blue]Reports saved to:[/] {outputDir}");

        return 0;
    }

    private static OutputFormat ParseFormat(string format) => format.ToLowerInvariant() switch
    {
        "json" => OutputFormat.Json,
        "html" => OutputFormat.Html,
        "markdown" or "md" => OutputFormat.Markdown,
        "all" => OutputFormat.All,
        _ => throw new ArgumentException($"Unknown format: {format}. Supported: json, html, markdown, all")
    };
}
