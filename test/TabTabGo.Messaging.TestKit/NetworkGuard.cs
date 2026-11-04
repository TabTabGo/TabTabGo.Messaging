using System.Diagnostics.Tracing;

namespace TabTabGo.Messaging.TestKit;

/// <summary>
/// Detects socket connects and DNS lookups made by the process. Unit tests derive from <see cref="OfflineTest"/>,
/// which asserts at the end of each test that nothing reached the network.
/// </summary>
public sealed class NetworkGuard : EventListener
{
    private static readonly NetworkGuard Instance = new();
    private static readonly object Gate = new();
    private static readonly List<string> Seen = new();

    private NetworkGuard()
    {
    }

    /// <summary>Starts listening (idempotent).</summary>
    public static void Start() => _ = Instance;

    /// <summary>Forgets earlier activity so a test only sees its own.</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            Seen.Clear();
        }
    }

    /// <summary>Network events seen since the last <see cref="Reset"/>.</summary>
    public static IReadOnlyList<string> Activity()
    {
        lock (Gate)
        {
            return Seen.ToArray();
        }
    }

    /// <summary>Throws when a socket connect or a DNS lookup was started since the last reset.</summary>
    public static void AssertNoNetworkActivity()
    {
        var activity = Activity();
        if (activity.Count > 0)
        {
            throw new InvalidOperationException("Unit test touched the network: " + string.Join(", ", activity.Distinct()));
        }
    }

    /// <inheritdoc />
    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name is "System.Net.Sockets" or "System.Net.NameResolution")
        {
            EnableEvents(eventSource, EventLevel.Informational, EventKeywords.All);
        }
    }

    /// <inheritdoc />
    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventName is "ConnectStart" or "ResolutionStart")
        {
            lock (Gate)
            {
                Seen.Add(eventData.EventSource.Name + "." + eventData.EventName);
            }
        }
    }
}

/// <summary>Base class of unit tests: fails the test when it opened a socket or resolved a name.</summary>
public abstract class OfflineTest : IDisposable
{
    /// <summary>Starts the guard and clears earlier activity.</summary>
    protected OfflineTest()
    {
        NetworkGuard.Start();
        NetworkGuard.Reset();
    }

    /// <inheritdoc />
    public void Dispose() => NetworkGuard.AssertNoNetworkActivity();
}
