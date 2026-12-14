using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TabTabGo.Messaging.TestKit;

/// <summary>One message accepted by <see cref="FakeSmtpServer"/>.</summary>
public sealed record ReceivedMail(string MailFrom, IReadOnlyList<string> Recipients, string Data, string? AuthUser);

/// <summary>
/// A minimal in-process SMTP server on a loopback port (EHLO, AUTH PLAIN, MAIL, RCPT, DATA, RSET, NOOP, QUIT) that keeps every
/// accepted message. It opens no connection to anything but the client that connects to it. Dispose it to stop it.
/// </summary>
public sealed class FakeSmtpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly List<ReceivedMail> _mails = new();
    private int _disposed;

    /// <summary>When true the server advertises and accepts AUTH PLAIN; the user name is kept on the mail.</summary>
    public bool OfferAuth { get; init; }

    /// <summary>The port the server listens on.</summary>
    public int Port { get; }

    /// <summary>The accepted messages, in order.</summary>
    public IReadOnlyList<ReceivedMail> Mails
    {
        get
        {
            lock (_mails)
            {
                return _mails.ToArray();
            }
        }
    }

    /// <summary>Starts the server on a free loopback port.</summary>
    public FakeSmtpServer(bool offerAuth = false)
    {
        OfferAuth = offerAuth;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoop);
    }

    private async Task AcceptLoop()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => Serve(client));
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task Serve(TcpClient client)
    {
        using var _ = client;
        try
        {
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            await using var writer = new StreamWriter(stream, new ASCIIEncoding()) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 fake.example.test ESMTP ready");
            string from = string.Empty;
            string? user = null;
            var rcpts = new List<string>();
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                var verb = line.Length >= 4 ? line[..4].ToUpperInvariant() : line.ToUpperInvariant();
                switch (verb)
                {
                    case "EHLO":
                        await writer.WriteLineAsync("250-fake.example.test");
                        if (OfferAuth) await writer.WriteLineAsync("250-AUTH PLAIN");
                        await writer.WriteLineAsync("250 8BITMIME");
                        break;
                    case "HELO":
                        await writer.WriteLineAsync("250 fake.example.test");
                        break;
                    case "AUTH":
                        user = DecodePlainUser(line);
                        await writer.WriteLineAsync("235 2.7.0 Authentication successful");
                        break;
                    case "MAIL":
                        from = line[(line.IndexOf(':') + 1)..].Trim().Split(' ')[0].Trim('<', '>');
                        rcpts = new List<string>();
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "RCPT":
                        rcpts.Add(line[(line.IndexOf(':') + 1)..].Trim().Split(' ')[0].Trim('<', '>'));
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync(_stop.Token) is { } dataLine && dataLine != ".")
                        {
                            data.Append(dataLine.StartsWith("..", StringComparison.Ordinal) ? dataLine[1..] : dataLine).Append("\r\n");
                        }

                        lock (_mails)
                        {
                            _mails.Add(new ReceivedMail(from, rcpts.ToArray(), data.ToString(), user));
                        }

                        await writer.WriteLineAsync("250 OK queued");
                        break;
                    case "QUIT":
                        await writer.WriteLineAsync("221 bye");
                        return;
                    default:
                        await writer.WriteLineAsync("250 OK");
                        break;
                }
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested || client.Connected == false)
        {
        }
        catch (IOException)
        {
        }
    }

    private static string? DecodePlainUser(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;
        var bytes = Convert.FromBase64String(parts[2]);
        var fields = Encoding.UTF8.GetString(bytes).Split('\0');
        return fields.Length >= 2 ? fields[1] : null;
    }

    /// <summary>Stops listening; running connections end with the cancellation.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _stop.Cancel();
        _listener.Stop();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }

        _stop.Dispose();
    }
}
