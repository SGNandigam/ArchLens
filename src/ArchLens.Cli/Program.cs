using ArchLens.Application.Interfaces;
using ArchLens.Application.Services;
using ArchLens.Domain.Enums;
using ArchLens.Infrastructure.Analyzers;
using ArchLens.Infrastructure.Builders;
using ArchLens.Infrastructure.Detectors;
using ArchLens.Infrastructure.Generators;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spectre.Console;
using System.CommandLine;
using System.CommandLine.NamingConventionBinder;

namespace ArchLens.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var rootCommand = new RootCommand("ArchLens — Architectural reverse engineering for .NET solutions")
        {
            Name = "archlens"
        };

        var analyzeCommand = Commands.AnalyzeCommand.Create();
        rootCommand.AddCommand(analyzeCommand);

        return await rootCommand.InvokeAsync(args);
    }

    internal static ServiceProvider BuildServiceProvider(LogLevel logLevel = LogLevel.Information)
    {
        var services = new ServiceCollection();

        // Logging
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(logLevel);
            builder.AddConsole(opts =>
            {
                opts.FormatterName = "simple";
            });
        });

        // Analyzers — register concrete type too for dry-run support
        services.AddSingleton<RoslynSolutionAnalyzer>();
        services.AddSingleton<ISolutionAnalyzer>(sp => sp.GetRequiredService<RoslynSolutionAnalyzer>());
        services.AddSingleton<IProjectAnalyzer, RoslynProjectAnalyzer>();
        services.AddSingleton<ITypeAnalyzer, RoslynTypeAnalyzer>();
        services.AddSingleton<IMethodAnalyzer, RoslynMethodAnalyzer>();

        // Builders
        services.AddSingleton<IDependencyGraphBuilder, DependencyGraphBuilder>();

        // Detectors
        services.AddSingleton<IArchitecturalDetector, CircularDependencyDetector>();
        services.AddSingleton<IArchitecturalDetector, LayerViolationDetector>();
        services.AddSingleton<IArchitecturalDetector, GodClassDetector>();
        services.AddSingleton<IArchitecturalDetector, CouplingDetector>();
        services.AddSingleton<IArchitecturalDetector, UnusedServiceDetector>();
        services.AddSingleton<IFlowChainDetector, FlowChainDetector>();

        // Report generators
        services.AddSingleton<IReportGenerator, JsonReportGenerator>();
        services.AddSingleton<IReportGenerator, MarkdownReportGenerator>();
        services.AddSingleton<IReportGenerator, HtmlReportGenerator>();

        // Orchestrator
        services.AddSingleton<AnalysisOrchestrator>();

        return services.BuildServiceProvider();
    }
}
