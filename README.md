# 🔍 ArchLens

**Production-grade architectural reverse engineering engine for .NET solutions.**

ArchLens is a fully offline CLI tool that analyzes .NET solutions using Roslyn, extracts architectural patterns, detects issues, and generates interactive reports — all without any external dependencies or telemetry.

---

## Quick Start

```bash
# Build the solution
dotnet build ArchLens.sln

# Analyze a .NET solution
dotnet run --project src/ArchLens.Cli -- analyze /path/to/your/solution.sln

# Specify output format
dotnet run --project src/ArchLens.Cli -- analyze /path/to/solution --format all

# With verbose logging
dotnet run --project src/ArchLens.Cli -- analyze /path/to/solution --format json --verbose

# Install as global tool
dotnet pack src/ArchLens.Cli
dotnet tool install --global --add-source ./src/ArchLens.Cli/bin/Release archlens
archlens analyze /path/to/solution
```

### Commands

| Command | Description |
|---------|-------------|
| `analyze <path>` | Analyze a .NET solution |
| `analyze <path> --format json` | Output JSON only |
| `analyze <path> --format html` | Output HTML visualization only |
| `analyze <path> --format markdown` | Output Markdown report only |
| `analyze <path> --format all` | Output all formats (default) |
| `analyze <path> --output <dir>` | Specify output directory |
| `analyze <path> --verbose` | Enable detailed logging |

---

## Architecture

ArchLens follows **Clean Architecture** with strict layering and SOLID principles.

```
┌─────────────────────────────────────────────┐
│              CLI Layer                       │
│  System.CommandLine + Spectre.Console        │
│  DI Container · Program Entry Point          │
├─────────────────────────────────────────────┤
│           Application Layer                  │
│  Interfaces · AnalysisOrchestrator           │
│  ISolutionAnalyzer · IReportGenerator        │
│  IArchitecturalDetector · IFlowChainDetector │
├─────────────────────────────────────────────┤
│          Infrastructure Layer                │
│  Roslyn Analyzers · Graph Builders           │
│  Detectors · Report Generators               │
│  MSBuildWorkspace · Symbol API               │
├─────────────────────────────────────────────┤
│             Domain Layer                     │
│  Models · Enums · Value Objects              │
│  SolutionModel · TypeModel · FlowChain       │
└─────────────────────────────────────────────┘
```

### Dependency Flow

```
CLI → Application → Domain
CLI → Infrastructure → Application → Domain
```

**Domain** has zero external dependencies. **Application** depends only on Domain. **Infrastructure** implements Application interfaces using Roslyn. **CLI** wires everything together via DI.

---

## What It Extracts

| Category | Details |
|----------|---------|
| **Project Graph** | All project references and package dependencies |
| **Namespace Graph** | Namespace-to-type mapping across projects |
| **Type Relationships** | Classes, interfaces, structs, records, enums, delegates |
| **Inheritance** | Base types and implemented interfaces |
| **Method Declarations** | All methods with parameters, return types, attributes |
| **Invocation Graph** | Method-to-method call relationships |
| **Constructor Injection** | DI dependency detection via constructor parameters |
| **Flow Chains** | Controller → Service → Repository patterns |

### What It Detects

| Issue | Detection Strategy |
|-------|-------------------|
| **Circular Dependencies** | DFS cycle detection on project and type graphs |
| **Layer Violations** | Convention-based layer inference with forbidden-edge rules |
| **God Classes** | Fan-in/fan-out + method/property count thresholds |
| **High Coupling** | Efferent coupling (Ce) exceeding threshold |
| **Unused Services** | Interfaces with implementations but no consumers |
| **Cross-Project Tight Coupling** | Types with excessive cross-boundary dependencies |

---

## Outputs

### 1. `architecture-model.json`
Full structured JSON with complete analysis data. Schema-typed and serializable with `System.Text.Json`.

### 2. `architecture-report.md`
Human-readable Markdown report with metrics tables, issue lists, flow chains, and top-N rankings.

### 3. `architecture-visualization.html`
Self-contained interactive HTML visualization:
- **Force-directed graph** (canvas-based, zero CDN)
- **Color-coded nodes** by type (class, interface, project, etc.)
- **Toggle filters** by node type
- **Search** nodes in real-time
- **Click** nodes to see details panel
- **Metrics dashboard** with summary stats
- **Issues panel** with severity indicators
- **Flow chain viewer**
- **Zoom and pan** support
- **Fully offline** — no external dependencies

---

## Extensibility Strategy

ArchLens is designed for extensibility through interfaces:

### Adding New Detectors
Implement `IArchitecturalDetector`:
```csharp
public class MyCustomDetector : IArchitecturalDetector
{
    public string DetectorName => "MyCustomDetector";
    public List<ArchitecturalIssue> Detect(SolutionModel solution) { ... }
}
```
Register in DI: `services.AddSingleton<IArchitecturalDetector, MyCustomDetector>();`

### Adding New Report Formats
Implement `IReportGenerator`:
```csharp
public class CsvReportGenerator : IReportGenerator
{
    public string Format => "csv";
    public Task GenerateAsync(AnalysisResult result, string outputDir, CancellationToken ct) { ... }
}
```

### Future Language Support
The `ITypeAnalyzer` and `IMethodAnalyzer` interfaces abstract away the Roslyn-specific implementation. Future analyzers for F#, VB.NET, or other languages can implement these interfaces.

---

## Performance

| Strategy | Implementation |
|----------|---------------|
| **Parallel compilation** | Projects compiled concurrently via `SemaphoreSlim` with processor-count scaling |
| **Symbol API** | Uses `INamedTypeSymbol` / `IMethodSymbol` instead of string parsing |
| **Lazy evaluation** | Syntax trees processed per-project, not held globally |
| **Edge deduplication** | `HashSet` prevents duplicate dependency edges |
| **Streaming reports** | Reports written directly to disk, not buffered in memory |
| **O(V+E) cycle detection** | DFS-based circular dependency detection |

### Memory Considerations
- MSBuildWorkspace compiles projects on-demand
- Compilations are scoped to project-level task delegates
- Type lookup dictionary uses case-insensitive comparison for O(1) access
- Graph data prepared just-in-time for HTML generation

---

## Testing

```bash
dotnet test tests/ArchLens.Tests --verbosity normal
```

| Test Suite | Coverage |
|------------|----------|
| `CircularDependencyDetectorTests` | Cycle detection, no-cycle, self-reference, graph helpers |
| `TypeAnalyzerTests` | Class/interface/struct extraction, inheritance, DI params |
| `FlowChainDetectorTests` | Full chain detection, partial chains, pattern matching |
| `DependencyGraphBuilderTests` | Edge construction, deduplication, all edge types |

---

## Project Structure

```
ArchLens/
├── ArchLens.sln
├── README.md
├── src/
│   ├── ArchLens.Domain/           # Models + Enums (zero dependencies)
│   │   ├── Enums/                 # TypeKind, DependencyType, etc.
│   │   └── Models/                # SolutionModel, TypeModel, etc.
│   ├── ArchLens.Application/      # Interfaces + Orchestrator
│   │   ├── Interfaces/            # ISolutionAnalyzer, IReportGenerator, etc.
│   │   └── Services/              # AnalysisOrchestrator
│   ├── ArchLens.Infrastructure/   # Roslyn implementations
│   │   ├── Analyzers/             # RoslynSolutionAnalyzer, etc.
│   │   ├── Detectors/             # CircularDependency, GodClass, etc.
│   │   ├── Builders/              # DependencyGraphBuilder
│   │   └── Generators/            # JSON, Markdown, HTML generators
│   └── ArchLens.Cli/              # CLI entry point
│       ├── Program.cs             # DI setup
│       └── Commands/              # AnalyzeCommand
└── tests/
    └── ArchLens.Tests/            # xUnit tests
        ├── Analyzers/
        ├── Detectors/
        └── Builders/
```

---

## Requirements

- .NET 8.0 SDK or later
- .NET SDK installed and discoverable by MSBuild Locator

---

## Future Roadmap

- [ ] **F# support** — Extend analyzers for F# projects
- [ ] **Solution comparison** — Diff two snapshots to track architectural drift
- [ ] **CI integration** — GitHub Actions / Azure DevOps pipeline support
- [ ] **Custom rules engine** — YAML-based detector configuration
- [ ] **NuGet package analysis** — Deep dependency tree visualization
- [ ] **Code coverage overlay** — Integrate test coverage into architecture view
- [ ] **Freemium licensing** — Community edition + Pro features
- [ ] **VS Code extension** — Real-time architecture analysis
- [ ] **Performance profiling** — Memory/CPU hotspot overlays
- [ ] **Architecture Decision Records** — Auto-detect and link ADRs

---

## License

MIT License — see [LICENSE](LICENSE) for details.

---

*Built with ❤️ by the ArchLens team*
