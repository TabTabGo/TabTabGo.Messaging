using System.Diagnostics;
using System.Net;
using System.Net.Http;
using DotNet.Testcontainers.Containers;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>
/// Readiness and retry rules of the Azurite fixture, kept apart from the container so they can be tested against a fake listener.
/// The host port of a container is published on all interfaces, but an unrelated local process can listen on 127.0.0.1 on the same port and
/// answer first (a 401 or 404 from a tool that is not Azurite); the probe therefore checks WHO answers, not only that somebody does.
/// </summary>
internal static class AzuriteReadiness
{
    /// <summary>What answered a probe request.</summary>
    internal enum ListenerKind
    {
        /// <summary>Azurite itself (a Server: Azurite-* header, or a storage-style XML failure with x-ms-request-id).</summary>
        Azurite,

        /// <summary>Something else (401, 404, HTML, a missing Azurite header): a foreign listener on the port.</summary>
        WrongListener,

        /// <summary>Nobody answered yet (connection refused or reset, a client timeout): the container may still be starting.</summary>
        NotAnswering,
    }

    /// <summary>Several consecutive answers came from something that is not Azurite.</summary>
    internal sealed class WrongListenerException(string message) : Exception(message);

    /// <summary>The queue service never answered in time. Never retried: a retry would hide a slow or broken emulator.</summary>
    internal sealed class ProbeTimeoutException(string message, Exception? inner) : TimeoutException(message, inner);

    /// <summary>
    /// Asks the endpoint for the account's queue list without credentials and says who answered. <paramref name="cancellationToken"/> is the probe's OWN deadline: when it
    /// fires (or an HttpClient timeout does) nobody answered in time and the result is <see cref="ListenerKind.NotAnswering"/>. Only a cancellation of
    /// <paramref name="callerToken"/> (the test's) propagates.
    /// </summary>
    internal static async Task<(ListenerKind Kind, string Detail)> IdentifyAsync(
        HttpClient http, Uri queueEndpoint, CancellationToken cancellationToken, CancellationToken callerToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, queueEndpoint.AbsoluteUri.TrimEnd('/') + "?comp=list");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var server = response.Headers.TryGetValues("Server", out var servers) ? string.Join(",", servers) : string.Empty;
            var hasRequestId = response.Headers.Contains("x-ms-request-id");
            var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            var detail = $"HTTP {(int)response.StatusCode}, Server: '{server}', Content-Type: '{contentType}', x-ms-request-id: {(hasRequestId ? "present" : "absent")}";
            var azurite = server.StartsWith("Azurite", StringComparison.OrdinalIgnoreCase)
                          || (hasRequestId && contentType.Contains("xml", StringComparison.OrdinalIgnoreCase));
            return (azurite ? ListenerKind.Azurite : ListenerKind.WrongListener, detail);
        }
        catch (HttpRequestException ex)
        {
            return (ListenerKind.NotAnswering, ex.Message);
        }
        catch (OperationCanceledException ex) when (!callerToken.IsCancellationRequested)
        {
            return (ListenerKind.NotAnswering, $"no answer in time ({ex.GetType().Name})");
        }
    }

    /// <summary>
    /// Polls until Azurite answers AND a real queue round trip succeeds. Three consecutive answers from something that is not Azurite throw
    /// <see cref="WrongListenerException"/> at once (no 60-second wait); running out of time throws <see cref="ProbeTimeoutException"/> with the last error and
    /// whatever <paramref name="describe"/> adds (mapped port, container log tail).
    /// </summary>
    internal static async Task WaitForAzuriteAsync(
        HttpClient http,
        Uri queueEndpoint,
        Func<Task> queueRoundTrip,
        Func<Task<string>> describe,
        TimeSpan limit,
        TimeSpan backoff,
        int wrongListenerLimit = 3,
        TimeSpan? probeTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var watch = Stopwatch.StartNew();
        Exception? last = null;
        var wrong = 0;
        while (watch.Elapsed < limit)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(probeTimeout ?? TimeSpan.FromSeconds(5));
            var (kind, detail) = await IdentifyAsync(http, queueEndpoint, cts.Token, cancellationToken);
            if (kind == ListenerKind.WrongListener)
            {
                if (++wrong >= wrongListenerLimit)
                {
                    throw new WrongListenerException($"{wrong} consecutive answers at {queueEndpoint} came from something that is not Azurite ({detail}).");
                }

                last = new InvalidOperationException(detail);
            }
            else
            {
                wrong = 0;
                if (kind == ListenerKind.Azurite)
                {
                    try
                    {
                        await queueRoundTrip();
                        return;
                    }
                    catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                    {
                        last = ex;
                    }
                }
                else
                {
                    last = new HttpRequestException(detail);
                }
            }

            await Task.Delay(backoff, cancellationToken);
        }

        string extra;
        try
        {
            extra = await describe();
        }
        catch (Exception ex)
        {
            extra = $"(no further detail: {ex.GetType().Name}: {ex.Message})";
        }

        throw new ProbeTimeoutException(
            $"The Azurite queue service at {queueEndpoint} did not answer a request within {limit.TotalSeconds:F0}s (last error: {last?.GetType().Name}: {last?.Message}). {extra}",
            last);
    }

    /// <summary>
    /// The container ports are published on 127.0.0.1 only when the Docker host that Testcontainers talks to is the local machine: localhost, any
    /// 127.0.0.0/8 or ::1 address, or a local unix socket / named pipe. A remote or non-loopback host (docker-in-docker, a remote DOCKER_HOST, a
    /// TESTCONTAINERS_HOST_OVERRIDE such as 192.168.1.56, host.docker.internal, a gateway IP) must keep the default binding, or the connection is refused.
    /// </summary>
    internal static bool IsLoopbackDockerHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var value = host.Trim();
        if (value.StartsWith("unix:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("npipe:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (value.Contains("://", StringComparison.Ordinal) && Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            value = uri.Host;
        }

        value = value.Trim('[', ']');
        return value.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(value, out var address) && IPAddress.IsLoopback(address));
    }

    /// <summary>
    /// True for the failures a second container can cure: a wrong listener, a cancellation, a Docker timeout, a ResourceReaper failure, a port that
    /// is already allocated or an address already in use. Never for a probe timeout, an assertion, or a pull or authentication error. A cancellation counts only when it
    /// comes from the START step: the probe turns its own cancellations into "not answering", and a caller cancellation is excluded by <see cref="RunWithRetryAsync"/>.
    /// </summary>
    internal static bool IsRetryable(Exception ex)
    {
        for (var inner = ex; inner != null; inner = inner.InnerException)
        {
            if (inner is ProbeTimeoutException)
            {
                return false;
            }
        }

        for (var inner = ex; inner != null; inner = inner.InnerException)
        {
            if (inner is WrongListenerException or OperationCanceledException or TimeoutException or ResourceReaperException
                || inner.Message.Contains("port is already allocated", StringComparison.OrdinalIgnoreCase)
                || inner.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Runs <paramref name="attempt"/>; when the FIRST attempt fails with a retryable failure the first failure is logged, <paramref name="cleanup"/> disposes whatever it
    /// left behind, and the attempt runs once more (a new container is a new random port). Any other failure, and the second failure, clean up and rethrow.
    /// </summary>
    internal static async Task RunWithRetryAsync(Func<int, Task> attempt, Func<Task> cleanup, Action<string> log, CancellationToken cancellationToken = default)
    {
        for (var number = 1; ; number++)
        {
            try
            {
                await attempt(number);
                return;
            }
            catch (Exception ex) when (number == 1 && !cancellationToken.IsCancellationRequested && IsRetryable(ex))
            {
                log($"the first attempt failed ({ex.GetType().Name}: {ex.Message}); disposing the container and retrying once on a new port");
                await cleanup();
            }
            catch (Exception)
            {
                await cleanup(); // no orphan on any path
                throw;
            }
        }
    }
}
