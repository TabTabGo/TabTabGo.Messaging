using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>The wrong-listener detection, fail-fast and recreate-once rules of the Azurite fixture, against fake listeners on 127.0.0.1 (no Docker needed).</summary>
[Trait("Category", "Integration")]
public sealed class AzuriteReadinessTests
{
    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(10);

    private static string Reply(string status, string headers, string body) =>
        $"HTTP/1.1 {status}\r\n{headers}Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";

    private static readonly string Unauthorized = Reply("401 Unauthorized", "Content-Type: application/json\r\n", "{\"error\":\"MCP server is running in restricted mode\"}");
    private static readonly string NotFound = Reply("404 Not Found", "Content-Type: text/plain; charset=utf-8\r\n", "not found");
    private static readonly string Html = Reply("200 OK", "Content-Type: text/html\r\n", "<html><body>hello</body></html>");
    private static readonly string Azurite = Reply("403 Forbidden", "Server: Azurite-Queue/3.34.0\r\nx-ms-request-id: 1\r\nContent-Type: application/xml\r\n", "<Error><Code>AuthenticationFailed</Code></Error>");
    private static readonly string StorageXml = Reply("403 Forbidden", "x-ms-request-id: 1\r\nContent-Type: application/xml\r\n", "<Error><Code>AuthenticationFailed</Code></Error>");

    private sealed class FakeServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private int _requests;

        private readonly List<TcpClient> _held = new();

        // A null response is a listener that accepts the connection and never answers.
        public FakeServer(string? response)
        {
            _listener.Start();
            _loop = Task.Run(() => ServeAsync(response));
        }

        public int Requests => Volatile.Read(ref _requests);

        public Uri Endpoint => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/devstoreaccount1");

        private async Task ServeAsync(string? response)
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    if (response == null)
                    {
                        var hung = await _listener.AcceptTcpClientAsync(_stop.Token);
                        Interlocked.Increment(ref _requests);
                        lock (_held)
                        {
                            _held.Add(hung);
                        }

                        continue;
                    }

                    using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    var stream = client.GetStream();
                    var buffer = new byte[8192];
                    var total = 0;
                    while (total < buffer.Length && !Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n"))
                    {
                        var read = await stream.ReadAsync(buffer.AsMemory(total), _stop.Token);
                        if (read == 0)
                        {
                            break;
                        }

                        total += read;
                    }

                    Interlocked.Increment(ref _requests);
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(response), _stop.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception)
                {
                    // one broken connection must not stop the fake
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            lock (_held)
            {
                foreach (var hung in _held)
                {
                    hung.Dispose();
                }
            }

            try
            {
                _loop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (Exception)
            {
                // stopping
            }

            _stop.Dispose();
        }
    }

    private static HttpClient Client() => new() { Timeout = TimeSpan.FromSeconds(30) };

    [Fact]
    public async Task IdentifyAsync_AzuriteAnswers_AreRecognised()
    {
        using var http = Client();
        foreach (var answer in new[] { Azurite, StorageXml })
        {
            using var server = new FakeServer(answer);

            var (kind, _) = await AzuriteReadiness.IdentifyAsync(http, server.Endpoint, CancellationToken.None);

            Assert.Equal(AzuriteReadiness.ListenerKind.Azurite, kind);
        }
    }

    [Fact]
    public async Task IdentifyAsync_ForeignAnswers_AreAWrongListener()
    {
        using var http = Client();
        foreach (var answer in new[] { Unauthorized, NotFound, Html })
        {
            using var server = new FakeServer(answer);

            var (kind, detail) = await AzuriteReadiness.IdentifyAsync(http, server.Endpoint, CancellationToken.None);

            Assert.Equal(AzuriteReadiness.ListenerKind.WrongListener, kind);
            Assert.Contains("HTTP", detail);
        }
    }

    [Fact]
    public async Task IdentifyAsync_NobodyListening_IsNotAnswering()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var http = Client();

        var (kind, _) = await AzuriteReadiness.IdentifyAsync(http, new Uri($"http://127.0.0.1:{port}/devstoreaccount1"), CancellationToken.None);

        Assert.Equal(AzuriteReadiness.ListenerKind.NotAnswering, kind);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(404)]
    [InlineData(200)]
    public async Task WaitForAzuriteAsync_WrongListener_FailsFastAfterThreeAnswers(int status)
    {
        using var server = new FakeServer(status == 401 ? Unauthorized : status == 404 ? NotFound : Html);
        using var http = Client();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await Assert.ThrowsAsync<AzuriteReadiness.WrongListenerException>(() =>
            AzuriteReadiness.WaitForAzuriteAsync(http, server.Endpoint, () => Task.CompletedTask, () => Task.FromResult(string.Empty), TimeSpan.FromSeconds(30), Fast));

        Assert.Equal(3, server.Requests);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task RunWithRetryAsync_WrongListener_RecreatesExactlyOnce()
    {
        using var wrong = new FakeServer(Unauthorized);
        using var genuine = new FakeServer(Azurite);
        using var http = Client();
        var attempts = 0;
        var cleanups = 0;
        var log = new List<string>();

        await AzuriteReadiness.RunWithRetryAsync(
            number =>
            {
                attempts++;
                return AzuriteReadiness.WaitForAzuriteAsync(
                    http, number == 1 ? wrong.Endpoint : genuine.Endpoint, () => Task.CompletedTask, () => Task.FromResult(string.Empty), TimeSpan.FromSeconds(30), Fast);
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            log.Add);

        Assert.Equal(2, attempts);
        Assert.Equal(1, cleanups);
        Assert.Equal(3, wrong.Requests);
        Assert.Equal(1, genuine.Requests);
        Assert.Single(log);
        Assert.Contains("WrongListenerException", log[0]);
    }

    [Fact]
    public async Task RunWithRetryAsync_WrongListenerTwice_StopsAfterTheSecondAttempt()
    {
        using var wrong = new FakeServer(NotFound);
        using var http = Client();
        var attempts = 0;
        var cleanups = 0;

        await Assert.ThrowsAsync<AzuriteReadiness.WrongListenerException>(() => AzuriteReadiness.RunWithRetryAsync(
            _ =>
            {
                attempts++;
                return AzuriteReadiness.WaitForAzuriteAsync(http, wrong.Endpoint, () => Task.CompletedTask, () => Task.FromResult(string.Empty), TimeSpan.FromSeconds(30), Fast);
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            _ => { }));

        Assert.Equal(2, attempts);
        Assert.Equal(2, cleanups);
        Assert.Equal(6, wrong.Requests);
    }

    [Fact]
    public async Task RunWithRetryAsync_ProbeTimeout_IsNeverRetried_AndNamesTheLastErrorAndTheDetail()
    {
        using var azurite = new FakeServer(Azurite);
        using var http = Client();
        var attempts = 0;
        var cleanups = 0;

        var ex = await Assert.ThrowsAsync<AzuriteReadiness.ProbeTimeoutException>(() => AzuriteReadiness.RunWithRetryAsync(
            _ =>
            {
                attempts++;
                return AzuriteReadiness.WaitForAzuriteAsync(
                    http, azurite.Endpoint, () => throw new InvalidOperationException("queue round trip failed"), () => Task.FromResult("Mapped queue port: 1234. Container log tail (stdout): started"), TimeSpan.FromMilliseconds(400), Fast);
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            _ => { }));

        Assert.Equal(1, attempts);
        Assert.Equal(1, cleanups);
        Assert.Contains("queue round trip failed", ex.Message);
        Assert.Contains("Mapped queue port: 1234", ex.Message);
        Assert.Contains("Container log tail (stdout)", ex.Message);
    }

    [Fact]
    public async Task RunWithRetryAsync_AssertionsAndOtherErrors_AreNeverRetried()
    {
        var attempts = 0;
        var cleanups = 0;

        await Assert.ThrowsAnyAsync<Exception>(() => AzuriteReadiness.RunWithRetryAsync(
            _ =>
            {
                attempts++;
                Assert.Equal(1, 2);
                return Task.CompletedTask;
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            _ => { }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AzuriteReadiness.RunWithRetryAsync(
            _ =>
            {
                attempts++;
                throw new InvalidOperationException("pull access denied for the image: authentication required");
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            _ => { }));

        Assert.Equal(2, attempts);
        Assert.Equal(2, cleanups);
    }

    [Theory]
    [InlineData("port is already allocated", true)]
    [InlineData("Bind for 0.0.0.0:49160 failed: port is already allocated", true)]
    [InlineData("listen tcp 0.0.0.0:49160: bind: Address already in use", true)]
    [InlineData("pull access denied", false)]
    public void IsRetryable_ReadsTheMessageAlongTheWholeChain(string message, bool expected)
    {
        Assert.Equal(expected, AzuriteReadiness.IsRetryable(new InvalidOperationException("could not start", new InvalidOperationException(message))));
    }

    [Fact]
    public void IsRetryable_CancellationsAndTimeoutsOfTheStart_AreRetried_ProbeTimeoutsAreNot()
    {
        Assert.True(AzuriteReadiness.IsRetryable(new TaskCanceledException()));
        Assert.True(AzuriteReadiness.IsRetryable(new TimeoutException("start did not finish")));
        Assert.True(AzuriteReadiness.IsRetryable(new InvalidOperationException("wrapped", new OperationCanceledException())));
        Assert.False(AzuriteReadiness.IsRetryable(new AzuriteReadiness.ProbeTimeoutException("probe", null)));
        Assert.False(AzuriteReadiness.IsRetryable(new InvalidOperationException("wrapped", new AzuriteReadiness.ProbeTimeoutException("probe", new TimeoutException()))));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.1.2.3", true)]
    [InlineData("::1", true)]
    [InlineData("[::1]", true)]
    [InlineData("tcp://127.0.0.1:2375", true)]
    [InlineData("tcp://localhost:2375", true)]
    [InlineData("unix:///var/run/docker.sock", true)]
    [InlineData("npipe://./pipe/docker_engine", true)]
    [InlineData("192.168.1.56", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("172.17.0.1", false)]
    [InlineData("host.docker.internal", false)]
    [InlineData("docker", false)]
    [InlineData("build-agent.example.org", false)]
    [InlineData("tcp://remote:2375", false)]
    [InlineData("tcp://192.168.1.56:2375", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsLoopbackDockerHost_OnlyTheLocalMachineIsLoopback(string? host, bool expected)
    {
        Assert.Equal(expected, AzuriteReadiness.IsLoopbackDockerHost(host));
    }

    [Fact]
    public async Task RunWithRetryAsync_HungListener_EndsInProbeTimeoutAfterOneAttempt_WithTheDetail()
    {
        using var hung = new FakeServer(null);
        using var http = Client();
        var attempts = 0;
        var cleanups = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var ex = await Assert.ThrowsAsync<AzuriteReadiness.ProbeTimeoutException>(() => AzuriteReadiness.RunWithRetryAsync(
            _ =>
            {
                attempts++;
                return AzuriteReadiness.WaitForAzuriteAsync(
                    http, hung.Endpoint, () => Task.CompletedTask, () => Task.FromResult("Mapped queue port: 4321. Container log tail (stdout): started"),
                    TimeSpan.FromSeconds(2), Fast, probeTimeout: TimeSpan.FromMilliseconds(300));
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            _ => { }));

        Assert.Equal(1, attempts);
        Assert.Equal(1, cleanups);
        Assert.True(hung.Requests >= 1);
        Assert.Contains("did not answer a request within 2s", ex.Message);
        Assert.Contains("last error", ex.Message);
        Assert.Contains("Mapped queue port: 4321", ex.Message);
        Assert.Contains("Container log tail (stdout)", ex.Message);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task IdentifyAsync_HungListener_IsNotAnswering_NotACancellation()
    {
        using var hung = new FakeServer(null);
        using var http = Client();
        using var perRequest = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var (kind, detail) = await AzuriteReadiness.IdentifyAsync(http, hung.Endpoint, perRequest.Token);

        Assert.Equal(AzuriteReadiness.ListenerKind.NotAnswering, kind);
        Assert.Contains("no answer in time", detail);
    }

    [Fact]
    public async Task IdentifyAsync_HttpClientTimeout_IsNotAnswering()
    {
        using var hung = new FakeServer(null);
        using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(300) };

        var (kind, _) = await AzuriteReadiness.IdentifyAsync(http, hung.Endpoint, CancellationToken.None);

        Assert.Equal(AzuriteReadiness.ListenerKind.NotAnswering, kind);
    }

    [Fact]
    public async Task WaitForAzuriteAsync_CallerCancellation_PropagatesPromptly_AndIsNotRetried()
    {
        using var hung = new FakeServer(null);
        using var http = Client();
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var attempts = 0;
        var cleanups = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AzuriteReadiness.RunWithRetryAsync(
            _ =>
            {
                attempts++;
                return AzuriteReadiness.WaitForAzuriteAsync(
                    http, hung.Endpoint, () => Task.CompletedTask, () => Task.FromResult(string.Empty), TimeSpan.FromSeconds(30), Fast,
                    probeTimeout: TimeSpan.FromSeconds(20), cancellationToken: caller.Token);
            },
            () =>
            {
                cleanups++;
                return Task.CompletedTask;
            },
            _ => { },
            caller.Token));

        Assert.Equal(1, attempts);
        Assert.Equal(1, cleanups);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }
}
