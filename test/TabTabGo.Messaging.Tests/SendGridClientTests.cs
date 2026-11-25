using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>SendGrid client: constructor shapes (8.0.0 callers keep binding), DI selection, and the SendEmail payload.</summary>
public class SendGridClientTests : OfflineTest
{
    private static IOptions<SendGridConfiguration> Config() =>
        Options.Create(new SendGridConfiguration { ApiKey = "test-key", FromEmail = "from@example.test", FromEmailDisplay = "From" });

    private static (SendGridEmailMessagingClient Client, RecordedHttpMessageHandler Handler) Client(params string[] fixtures)
    {
        var handler = new RecordedHttpMessageHandler();
        foreach (var fixture in fixtures) handler.RespondFromFixture("sendgrid", fixture);
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        return (new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance, Config(), new RecordingMessageService<EmailMessage>(), factory.Object), handler);
    }

    // ---- constructor shapes (architect item 7) -----------------------------------------------------------------

    [Fact]
    public void ThreeArgumentConstructor_ExistsUnchanged_WithARequiredMessageService()
    {
        var ctor = typeof(SendGridEmailMessagingClient).GetConstructor(new[]
        {
            typeof(Microsoft.Extensions.Logging.ILogger<SendGridEmailMessagingClient>), typeof(IOptions<SendGridConfiguration>), typeof(IMessageService<EmailMessage>),
        });

        Assert.NotNull(ctor);
        // The 8.0.0 metadata signature is unchanged; the parameter is required in source so two arguments bind to the four-argument constructor.
        Assert.False(ctor!.GetParameters()[2].IsOptional);
        Assert.Contains(typeof(SendGridEmailMessagingClient).GetConstructors(), c => c.GetParameters().Length == 3);
    }

    [Fact]
    public void SourceCompatibility_TwoAndThreeArgumentCalls_Compile()
    {
        // Compile-time test: with 8.0.1 the two-argument call used to be ambiguous (CS0121); it compiled against 8.0.0.
        var logger = NullLogger<SendGridEmailMessagingClient>.Instance;
        var twoArguments = new SendGridEmailMessagingClient(logger, Config());
        var threeArguments = new SendGridEmailMessagingClient(logger, Config(), new RecordingMessageService<EmailMessage>());
        var threeWithNull = new SendGridEmailMessagingClient(logger, Config(), null!);

        Assert.NotNull(twoArguments);
        Assert.NotNull(threeArguments);
        Assert.NotNull(threeWithNull);
    }

    [Fact]
    public void FourArgumentConstructor_TakesAnOptionalMessageServiceAndAnOptionalFactory()
    {
        var ctor = typeof(SendGridEmailMessagingClient).GetConstructor(new[]
        {
            typeof(Microsoft.Extensions.Logging.ILogger<SendGridEmailMessagingClient>), typeof(IOptions<SendGridConfiguration>),
            typeof(IMessageService<EmailMessage>), typeof(IHttpClientFactory),
        });

        Assert.NotNull(ctor);
        Assert.True(ctor!.GetParameters()[2].IsOptional);
        Assert.True(ctor.GetParameters()[3].IsOptional);
    }

    [Fact]
    public async Task Di_WithFactoryAndMessageService_ResolvesTheFourArgumentConstructor()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "accepted-202");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Config());
        services.AddSingleton<IMessageService<EmailMessage>>(new RecordingMessageService<EmailMessage>());
        services.AddHttpClient(SendGridEmailMessagingClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        services.AddScoped<SendGridEmailMessagingClient>();
        using var provider = services.BuildServiceProvider();

        var client = provider.CreateScope().ServiceProvider.GetRequiredService<SendGridEmailMessagingClient>();
        var result = await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.True(result.Succeeded);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void Di_WithoutFactoryOrMessageService_ResolvesTheThreeArgumentConstructor()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Config());
        services.AddScoped<SendGridEmailMessagingClient>();
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.CreateScope().ServiceProvider.GetRequiredService<SendGridEmailMessagingClient>());
    }

    [Fact]
    public async Task Send_WithoutFactory_UsesTheFallbackClient_ForEverySend()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "accepted-202").RespondFromFixture("sendgrid", "accepted-202");
        var fallback = new HttpClient(handler, disposeHandler: false);
        var client = new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance, Config(), null!, fallback);

        var first = await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);
        await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.True(first.Succeeded);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("Bearer test-key", handler.Requests[0].Headers["Authorization"]);
    }

    // ---- SendEmail payload ---------------------------------------------------------------------------------------

    [Fact]
    public async Task SendEmail_BuildsTheV3Payload_WithCcBccAndHtml()
    {
        var (client, handler) = Client("accepted-202");

        var result = await client.SendEmail(new MailAddress("from@example.test", "From Name"), new[] { new MailAddress("to@example.test", "To Name") },
            new[] { new MailAddress("cc@example.test") }, new[] { new MailAddress("bcc@example.test") }, "Subject line", "<b>hi</b>", true, null!);

        Assert.True(result.Succeeded);
        var body = JObject.Parse(handler.Requests[0].Body!);
        Assert.Equal("Subject line", (string)body["subject"]!);
        Assert.Equal("from@example.test", (string)body["from"]!["email"]!);
        Assert.Equal("To Name", (string)body["personalizations"]![0]!["to"]![0]!["name"]!);
        Assert.Equal("cc@example.test", (string)body["personalizations"]![0]!["cc"]![0]!["email"]!);
        Assert.Equal("bcc@example.test", (string)body["personalizations"]![0]!["bcc"]![0]!["email"]!);
        Assert.Equal("text/html", (string)body["content"]![0]!["type"]!);
    }

    [Fact]
    public async Task SendEmail_PlainText_AndBase64Attachment()
    {
        var (client, handler) = Client("accepted-202");
        var files = new List<KeyValuePair<string, Stream>> { new("a.txt", new MemoryStream("abc"u8.ToArray())) };

        await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") }, null!, null!, "s", "plain", false, files);

        var body = JObject.Parse(handler.Requests[0].Body!);
        Assert.Equal("text/plain", (string)body["content"]![0]!["type"]!);
        Assert.Equal("a.txt", (string)body["attachments"]![0]!["filename"]!);
        Assert.Equal(Convert.ToBase64String("abc"u8.ToArray()), (string)body["attachments"]![0]!["content"]!);
    }

    [Fact]
    public async Task SendEmail_StringOverload_MapsAddresses()
    {
        var (client, handler) = Client("accepted-202");

        var result = await client.SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null!);

        Assert.True(result.Succeeded);
        Assert.Equal("to@example.test", (string)JObject.Parse(handler.Requests[0].Body!)["personalizations"]![0]!["to"]![0]!["email"]!);
    }

    [Fact]
    public async Task SendEmail_ToOnlyOverload_UsesConfiguredFrom()
    {
        var (client, handler) = Client("accepted-202");

        await client.SendEmail(new[] { new MailAddress("to@example.test") }, "s", "b", false);

        Assert.Equal("from@example.test", (string)JObject.Parse(handler.Requests[0].Body!)["from"]!["email"]!);
    }

    [Fact]
    public async Task SendEmail_Unauthorized_IsAFailedResult_WithoutTheKeyInTheError()
    {
        var (client, _) = Client("unauthorized-401");

        var result = await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("test-key", result.Exception?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task SendEmail_FailedResult_IsAMessageException_WithTheProviderAddressMaskedInDetail()
    {
        var handler = new RecordedHttpMessageHandler().Respond(System.Net.HttpStatusCode.BadRequest,
            "{\"errors\":[{\"message\":\"The to address secret.person@example.test does not contain a valid address\"}]}");
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        var client = new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance, Config(), new RecordingMessageService<EmailMessage>(), factory.Object);

        var result = await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.False(result.Succeeded);
        var error = Assert.IsType<TabTabGo.Messaging.Exceptions.MessageException>(result.Exception);
        Assert.Equal("SEND_MESSAGE_EMAIL_FAILED", error.Code);
        Assert.Contains("[email]", error.Detail);
        Assert.DoesNotContain("secret.person", error.Detail);
        Assert.DoesNotContain("secret.person", error.ToString());
    }

    [Fact]
    public async Task SendMessage_Success_RecordsDraftThenSent()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "accepted-202");
        var service = new RecordingMessageService<EmailMessage>();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        var client = new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance, Config(), service, factory.Object);
        var message = new EmailMessage { Subject = "s", Body = "b", Properties = new Dictionary<string, object>() };
        message.Participants.Add(new Sender { Email = "from@example.test" });
        message.Participants.Add(new Recipient { Email = "to@example.test" });

        Assert.True(await client.SendMessage(message));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
    }
}
