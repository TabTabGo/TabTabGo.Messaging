using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace TabTabGo.Messaging.Text.SmartSmsGateway.Tests;

/// <summary>
/// Spec rev 25, R111 (fix round G4): the static constructor, which creates the pooled HttpClient used when no
/// IHttpClientFactory is registered. Reading the transport does not send anything.
/// </summary>
public class SmartSmsMethodCoverageTests : OfflineTest
{
    private static HttpClient Transport(SmartSmsGatewayMessagingClient client) =>
        ((Func<HttpClient>)typeof(SmartSmsGatewayMessagingClient).GetField("_httpClient", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(client)!)();

    [Fact]
    public void WithoutAnHttpClientFactory_EveryClientUsesTheOneSharedPooledClient()
    {
        var options = Options.Create(new SmartSmsGatewayConfiguration { RequestUrl = "https://sms.example.test/send", SenderId = "SENDER" });

        var first = Transport(new SmartSmsGatewayMessagingClient(options, NullLogger<SmartSmsGatewayMessagingClient>.Instance, null));
        var second = Transport(new SmartSmsGatewayMessagingClient(options, NullLogger<SmartSmsGatewayMessagingClient>.Instance, null, (IHttpClientFactory?)null));

        Assert.NotNull(first);
        Assert.Same(first, second);
    }
}
