using System.Diagnostics;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>
/// A fact of the integration tier (<c>Category=Integration</c>). It is skipped with a clear message when no Docker
/// daemon answers, so a developer without Docker still gets a green local run (CI always has Docker).
/// </summary>
public sealed class DockerFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> DockerAvailable = new(Probe);

    /// <summary>Marks the test as skipped when Docker is not available (never on CI).</summary>
    public DockerFactAttribute([System.Runtime.CompilerServices.CallerFilePath] string? sourceFilePath = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!IsDockerAvailable && !IsCi)
        {
            Skip = "Docker is not available: integration tier skipped (it always runs in CI).";
        }
    }

    /// <summary>True on CI, where a missing Docker daemon must fail the run instead of skipping the tier.</summary>
    public static bool IsCi =>
        string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when a Docker daemon answered a version probe.</summary>
    public static bool IsDockerAvailable => DockerAvailable.Value;

    private static bool Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("docker", "version --format {{.Server.Version}}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            return process != null && process.WaitForExit(15000) && process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
