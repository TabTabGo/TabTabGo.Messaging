using System.Diagnostics;
using System.Runtime.CompilerServices;
using Xunit.Abstractions;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>
/// Gives every slow or failing step of the integration tier a name: each step runs under an explicit deadline, its
/// elapsed time goes to the test output, and a timeout throws a <see cref="TimeoutException"/> that names the test, the
/// step and the limit (instead of a generic 30-second client timeout surfacing somewhere else).
/// </summary>
public sealed class Diag
{
    private readonly ITestOutputHelper _output;
    private readonly string _test;

    /// <summary>Creates the helper for the test that calls it (the caller's member name is the test name).</summary>
    public Diag(ITestOutputHelper output, [CallerMemberName] string test = "")
    {
        _output = output;
        _test = test;
    }

    /// <summary>Runs <paramref name="action"/> with a deadline; the step name appears in the timeout message and the log.</summary>
    public async Task<T> RunAsync<T>(string step, TimeSpan limit, Func<CancellationToken, Task<T>> action)
    {
        var watch = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource(limit);
        var work = action(cts.Token);
        var finished = await Task.WhenAny(work, Task.Delay(limit));
        if (finished != work)
        {
            _output.WriteLine($"[{_test}] step '{step}' TIMED OUT after {watch.Elapsed.TotalSeconds:F1}s (limit {limit.TotalSeconds:F0}s)");
            throw new TimeoutException($"Integration test '{_test}': step '{step}' did not finish within {limit.TotalSeconds:F0}s.");
        }

        try
        {
            return await work;
        }
        finally
        {
            _output.WriteLine($"[{_test}] step '{step}' took {watch.Elapsed.TotalSeconds:F1}s");
        }
    }

    /// <summary>Runs a task without a result with a deadline.</summary>
    public Task RunAsync(string step, TimeSpan limit, Func<CancellationToken, Task> action) =>
        RunAsync<bool>(step, limit, async token =>
        {
            await action(token);
            return true;
        });

    /// <summary>Runs synchronous work (for example a blocking Connect) on the thread pool with a deadline.</summary>
    public Task RunBlockingAsync(string step, TimeSpan limit, Action action) =>
        RunAsync(step, limit, _ => Task.Run(action));
}
