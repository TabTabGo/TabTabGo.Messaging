using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace TabTabGo.Messaging.Text.SmartSmsGateway.Tests;

/// <summary>Round-2 fixes of the SmartSms client: redacted error property, unicode flag, https only.</summary>
public class SmartSmsRound2Tests : OfflineTest
{
    private static (SmartSmsGatewayMessagingClient Client, RecordedHttpMessageHandler Handler) Rig(string body)
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, body);
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        var config = Options.Create(new SmartSmsGatewayConfiguration { Username = "user", Password = "pw", RequestUrl = "https://sms.example.test/send", SenderId = "S" });
        return (new SmartSmsGatewayMessagingClient(config, NullLogger<SmartSmsGatewayMessagingClient>.Instance, null, factory.Object), handler);
    }

    private const string Ok = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"OK\"}]}}";

    [Fact]
    public async Task Send_ErrorProperty_IsRedactedAndCapped()
    {
        var error = "rejected +971501234567 for bob@example.org " + new string('x', 600);
        var body = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"OK\"},{\"messageid\":\"m2\",\"status\":\"FAILED\",\"error\":\"" + error + "\"}]}}";
        var (client, _) = Rig(body);

        var result = await client.SendText(new[] { "+1", "+2" }, "hi");

        var text = (string)result.Properties!["error"];
        Assert.DoesNotContain("971501234567", text);
        Assert.DoesNotContain("example.org", text);
        Assert.True(text.Length <= 203);
    }

    [Theory]
    [InlineData("hello world 123 {ok} [x] ~ €", 0)]
    [InlineData("مرحبا بالعالم", 1)]
    [InlineData("hello م", 1)]
    [InlineData("smile \U0001F600", 1)]
    [InlineData("curly ’ quote", 1)]
    [InlineData("", 0)]
    public async Task Send_UnicodeFlag_FollowsTheGsmAlphabet(string text, int expected)
    {
        var (client, handler) = Rig(Ok);

        await client.SendText(new[] { "+15550100" }, text);

        Assert.Equal(expected, (int)JObject.Parse(handler.Requests[0].Body!)["data"]!["messages"]![0]!["unicode"]!);
    }

    [Theory]
    [InlineData("http://sms.example.test/send", false)]
    [InlineData("HTTP://sms.example.test/send", false)]
    [InlineData("https://sms.example.test/send", true)]
    [InlineData("ftp://sms.example.test/send", false)]
    [InlineData("/relative", false)]
    public async Task Validator_RequiresHttps(string url, bool valid)
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(o =>
        {
            o.Username = "u";
            o.Password = "p";
            o.RequestUrl = url;
        }));

        var failures = await DiHelper.StartupFailuresAsync(provider);

        Assert.Equal(valid, failures.Count == 0);
    }
}
