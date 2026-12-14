using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>
/// Proves the certificate callback is wired into the real MailKit connection (ImapEmailMessagingClient ctor): a loopback
/// TLS listener with a self-signed certificate that speaks just enough IMAP (greeting, CAPABILITY, LOGOUT).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ImapCertificateTests : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 _certificate;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _server;
    private readonly ITestOutputHelper _output;

    public ImapCertificateTests(ITestOutputHelper output)
    {
        _output = output;
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
        using var selfSigned = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        _certificate = X509CertificateLoader.LoadPkcs12(selfSigned.Export(X509ContentType.Pkcs12), null);

        _listener.Start();
        _server = Task.Run(ServeAsync);
    }

    private int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
                // Closing the socket on stop unblocks a read that is still waiting (the connection is left open by the client).
                using var closeOnStop = _stop.Token.Register(client.Dispose);
                using var tls = new SslStream(client.GetStream(), false);
                using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
                {
                    handshake.CancelAfter(TimeSpan.FromSeconds(5));
                    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                    {
                        ServerCertificate = _certificate,
                        ClientCertificateRequired = false,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    }, handshake.Token);
                }

                using var reader = new StreamReader(tls);
                using var writer = new StreamWriter(tls) { AutoFlush = true, NewLine = "\r\n" };
                await writer.WriteLineAsync("* OK IMAP4rev1 test server ready");
                string? line;
                while ((line = await reader.ReadLineAsync(_stop.Token)) != null)
                {
                    var parts = line.Split(' ', 3);
                    var tag = parts[0];
                    var command = parts.Length > 1 ? parts[1].ToUpperInvariant() : string.Empty;
                    if (command == "CAPABILITY")
                    {
                        await writer.WriteLineAsync("* CAPABILITY IMAP4rev1");
                    }
                    else if (command == "LOGOUT")
                    {
                        await writer.WriteLineAsync("* BYE");
                    }

                    await writer.WriteLineAsync($"{tag} OK {command} completed");
                    if (command == "LOGOUT")
                    {
                        break;
                    }
                }
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // A rejected or timed-out handshake ends this connection; wait for the next one.
            }
            finally
            {
                client?.Dispose();
            }
        }
    }

    private ImapEmailMessagingClient Client(bool allowInvalid) => new(
        Options.Create(new EmailConfiguration { Server = "127.0.0.1", ServerPort = Port, EnableSSL = true, AllowInvalidCertificates = allowInvalid }),
        NullLogger<ImapEmailMessagingClient>.Instance);

    private ImapEmailMessagingClient ShortClient(bool allowInvalid)
    {
        var client = Client(allowInvalid);
        client.SetTimeout(10_000);
        return client;
    }

    [Fact]
    public async Task Connect_SelfSignedCertificate_IsRejected()
    {
        var client = ShortClient(allowInvalid: false);
        try
        {
            var ex = await Assert.ThrowsAsync<TabTabGo.Messaging.Exceptions.MessageException>(() => new Diag(_output).RunBlockingAsync(
                "IMAP Connect to the loopback TLS listener (must be rejected)", TimeSpan.FromSeconds(20), () => client.Connect("127.0.0.1", Port, true)));

            Assert.Equal("MESSAGING_IMAP_CONNECT_FAILED", ex.Code);
            Assert.Contains("SslHandshake", ex.InnerException!.Message);
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task Connect_SelfSignedCertificate_IsAccepted_WithAllowInvalidCertificates()
    {
        var client = ShortClient(allowInvalid: true);
        try
        {
            await new Diag(_output).RunBlockingAsync("IMAP Connect to the loopback TLS listener (must be accepted)", TimeSpan.FromSeconds(20),
                () => client.Connect("127.0.0.1", Port, true));
        }
        finally
        {
            client.Dispose();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        try { _server.Wait(TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
        if (!_server.IsCompleted)
        {
            throw new TimeoutException("The IMAP test server did not stop within 5 s.");
        }

        _certificate.Dispose();
        _stop.Dispose();
    }
}
