using System.Runtime.InteropServices;
using Microsoft.Build.Locator;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Platform;

/// <summary>
/// macOS-specific .NET SDK resolution and MSBuild environment configuration.
/// Handles DOTNET_ROOT, MSBuildSDKsPath, SDK discovery, and provides
/// actionable diagnostic messages for common macOS SDK issues.
/// </summary>
public static class MacOsSdkResolver
{
    private static readonly string[] KnownDotnetPaths =
    [
        "/usr/local/share/dotnet",
        "/opt/homebrew/share/dotnet",
        "/opt/homebrew/opt/dotnet/libexec",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet")
    ];

    /// <summary>
    /// Ensures the MSBuild/SDK environment is configured for the current platform.
    /// Must be called BEFORE MSBuildLocator.RegisterInstance.
    /// </summary>
    public static void EnsureEnvironment(ILogger logger)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            logger.LogDebug("Non-macOS platform detected: {OS}", RuntimeInformation.OSDescription);
            return;
        }

        logger.LogInformation("macOS detected: {Arch}", RuntimeInformation.OSArchitecture);

        // Step 1: Resolve DOTNET_ROOT
        var dotnetRoot = ResolveDotnetRoot(logger);
        if (dotnetRoot is null)
        {
            logger.LogError(
                "Cannot locate .NET SDK installation. " +
                "Install from https://dotnet.microsoft.com/download or set DOTNET_ROOT manually.\n" +
                "  Searched: {Paths}", string.Join(", ", KnownDotnetPaths));
            throw new InvalidOperationException(
                "No .NET SDK installation found on macOS. " +
                "Run: brew install dotnet-sdk OR download from https://dotnet.microsoft.com/download");
        }

        // Step 2: Set DOTNET_ROOT if not already set
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")))
        {
            Environment.SetEnvironmentVariable("DOTNET_ROOT", dotnetRoot);
            logger.LogInformation("Set DOTNET_ROOT={Root}", dotnetRoot);
        }
        else
        {
            logger.LogDebug("DOTNET_ROOT already set: {Root}",
                Environment.GetEnvironmentVariable("DOTNET_ROOT"));
        }

        // Step 3: Resolve and set MSBuildSDKsPath
        var sdksPath = ResolveMSBuildSdksPath(dotnetRoot, logger);
        if (sdksPath is not null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MSBuildSDKsPath")))
        {
            Environment.SetEnvironmentVariable("MSBuildSDKsPath", sdksPath);
            logger.LogInformation("Set MSBuildSDKsPath={Path}", sdksPath);
        }

        // Step 4: Log SDK inventory
        LogInstalledSdks(dotnetRoot, logger);
    }

    /// <summary>
    /// Validates that MSBuildLocator can find Visual Studio / SDK instances.
    /// Returns the best instance or throws with actionable guidance.
    /// </summary>
    public static VisualStudioInstance ResolveAndValidateInstance(ILogger logger)
    {
        var instances = MSBuildLocator.QueryVisualStudioInstances().ToList();

        if (instances.Count == 0)
        {
            var msg = RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? "No MSBuild instances found on macOS.\n" +
                  "TROUBLESHOOTING:\n" +
                  "  1. Verify SDK: dotnet --list-sdks\n" +
                  "  2. Set DOTNET_ROOT: export DOTNET_ROOT=/usr/local/share/dotnet\n" +
                  "  3. Reinstall: brew install dotnet-sdk\n" +
                  "  4. ARM Mac (M1/M2): Ensure arm64 SDK variant is installed"
                : "No MSBuild instances found. Ensure the .NET SDK is installed. " +
                  "Run: dotnet --list-sdks to verify.";

            throw new InvalidOperationException(msg);
        }

        logger.LogInformation("Found {Count} MSBuild instance(s):", instances.Count);
        foreach (var inst in instances)
        {
            logger.LogInformation("  SDK {Version} at {Path} ({Type})",
                inst.Version, inst.MSBuildPath, inst.DiscoveryType);
        }

        // Prefer highest version
        var best = instances.OrderByDescending(i => i.Version).First();
        logger.LogInformation("Selected MSBuild SDK {Version}", best.Version);

        return best;
    }

    /// <summary>
    /// Returns macOS-specific MSBuildWorkspace properties that help
    /// SDK-style projects resolve correctly.
    /// </summary>
    public static Dictionary<string, string> GetWorkspaceProperties()
    {
        var props = new Dictionary<string, string>
        {
            ["CheckForSystemRuntimeDependency"] = "true",
            ["DesignTimeBuild"] = "true",
            ["BuildingInsideVisualStudio"] = "false",
            ["SkipCompilerExecution"] = "true",
            ["ProvideCommandLineArgs"] = "true"
        };

        // On macOS, help MSBuild locate the runtime directory
        var dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(dotnetRoot))
        {
            props["DotNetRoot"] = dotnetRoot + Path.DirectorySeparatorChar;
        }

        return props;
    }

    /// <summary>
    /// Provides a formatted diagnostic string for macOS troubleshooting.
    /// </summary>
    public static string GetDiagnosticInfo()
    {
        var lines = new List<string>
        {
            "=== ArchLens macOS Diagnostics ===",
            $"OS: {RuntimeInformation.OSDescription}",
            $"Arch: {RuntimeInformation.OSArchitecture}",
            $"Process Arch: {RuntimeInformation.ProcessArchitecture}",
            $"Runtime: {RuntimeInformation.FrameworkDescription}",
            $"DOTNET_ROOT: {Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? "(not set)"}",
            $"MSBuildSDKsPath: {Environment.GetEnvironmentVariable("MSBuildSDKsPath") ?? "(not set)"}",
            $"PATH dotnet: {FindDotnetOnPath() ?? "(not found)"}"
        };

        return string.Join(Environment.NewLine, lines);
    }

    private static string? ResolveDotnetRoot(ILogger logger)
    {
        // Check environment variable first
        var envRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(envRoot) && Directory.Exists(envRoot))
        {
            logger.LogDebug("DOTNET_ROOT from environment: {Root}", envRoot);
            return envRoot;
        }

        // Check known paths
        foreach (var candidate in KnownDotnetPaths)
        {
            if (Directory.Exists(candidate) &&
                (File.Exists(Path.Combine(candidate, "dotnet")) ||
                 Directory.Exists(Path.Combine(candidate, "sdk"))))
            {
                logger.LogDebug("Found dotnet root at: {Path}", candidate);
                return candidate;
            }
        }

        // Fallback: resolve from PATH
        var pathDotnet = FindDotnetOnPath();
        if (pathDotnet is not null)
        {
            var realPath = ResolveSymlink(pathDotnet);
            var dir = Path.GetDirectoryName(realPath);
            if (dir is not null && Directory.Exists(Path.Combine(dir, "sdk")))
            {
                logger.LogDebug("Resolved dotnet root from PATH: {Path}", dir);
                return dir;
            }
        }

        return null;
    }

    private static string? ResolveMSBuildSdksPath(string dotnetRoot, ILogger logger)
    {
        var sdkDir = Path.Combine(dotnetRoot, "sdk");
        if (!Directory.Exists(sdkDir))
        {
            logger.LogWarning("SDK directory not found: {Path}", sdkDir);
            return null;
        }

        // Find highest version SDK directory
        var sdkVersionDirs = Directory.GetDirectories(sdkDir)
            .Select(d => new DirectoryInfo(d))
            .OrderByDescending(d => d.Name)
            .ToList();

        if (sdkVersionDirs.Count == 0)
        {
            logger.LogWarning("No SDK version directories found in {Path}", sdkDir);
            return null;
        }

        var latestSdk = sdkVersionDirs.First();
        var sdksPath = Path.Combine(latestSdk.FullName, "Sdks");

        if (Directory.Exists(sdksPath))
        {
            logger.LogDebug("MSBuildSDKsPath resolved: {Path}", sdksPath);
            return sdksPath;
        }

        logger.LogWarning("Sdks directory not found at: {Path}", sdksPath);
        return null;
    }

    private static void LogInstalledSdks(string dotnetRoot, ILogger logger)
    {
        var sdkDir = Path.Combine(dotnetRoot, "sdk");
        if (!Directory.Exists(sdkDir)) return;

        var sdks = Directory.GetDirectories(sdkDir)
            .Select(Path.GetFileName)
            .Where(n => n is not null && char.IsDigit(n[0]))
            .OrderByDescending(n => n)
            .ToList();

        logger.LogInformation("Installed .NET SDKs: {Sdks}", string.Join(", ", sdks));
    }

    private static string? FindDotnetOnPath()
    {
        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathVar)) return null;

        var separator = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':';
        foreach (var dir in pathVar.Split(separator))
        {
            var candidate = Path.Combine(dir, "dotnet");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string ResolveSymlink(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget is not null)
                return info.LinkTarget;
            return path;
        }
        catch
        {
            return path;
        }
    }
}
