using System.Net.Http;
using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Text.Twilio;
using TabTabGo.Messaging.TestKit;
using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Tests;

/// <summary>
/// Spec rev 25, R108: the observable shape of the four CS1998 methods, pinned before the warning fix so the fix provably changes
/// nothing. UpdateMessage hands back a faulted task (it never throws synchronously); the Twilio clients block on Task.WaitAll, so a
/// transport failure surfaces as an AggregateException, not as the inner exception (that is MSG-47, a v10 change).
/// </summary>
public class R108CharacterizationTests : OfflineTest
{
    private sealed class MinimalEmailClient : BaseEmailMessagingClient
    {
        public MinimalEmailClient()
            : base(NullLogger<BaseEmailMessagingClient>.Instance, Options.Create(new EmailConfiguration { FromEmail = "a@example.test" }))
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
            IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
            MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default) =>
            Task.FromResult(new MessageResult { Succeeded = true });
    }

    private static Task<bool> UpdateMessage(string client) => client switch
    {
        "email" => new MinimalEmailClient().UpdateMessage(Guid.NewGuid(), new EmailMessage()),
        "notification" => new NotificationManager(NullLogger<NotificationManager>.Instance, Array.Empty<INotificationProvider>())
            .UpdateMessage(Guid.NewGuid(), new NotificationMessage()),
        _ => throw new ArgumentOutOfRangeException(nameof(client), client, null),
    };

    [Theory]
    [InlineData("email")]
    [InlineData("notification")]
    public void UpdateMessage_ReturnsFaultedTask_DoesNotThrowSynchronously(string client)
    {
        var task = UpdateMessage(client);

        Assert.True(task.IsFaulted);
        Assert.IsType<NotImplementedException>(Assert.Single(task.Exception!.InnerExceptions));
    }

    private static Task<MessageResult> SendText(string client, ITwilioRestClient restClient)
    {
        var options = Options.Create(new TwilioConfiguration { AccountsId = "ACtestaccount", AuthToken = "test-value", SenderId = "+10000000000" });
        return client switch
        {
            "sms" => new TwilioSmsMessagingClient(options, NullLogger<TwilioSmsMessagingClient>.Instance, null!, restClient)
                .SendText(new[] { "+15550100" }, "hi"),
            "whatsapp" => new TwilioWhatsAppMessagingClient(options, NullLogger<TwilioSmsMessagingClient>.Instance, null!, restClient)
                .SendText(new[] { "+15550100" }, "hi"),
            _ => throw new ArgumentOutOfRangeException(nameof(client), client, null),
        };
    }

    [Theory]
    [InlineData("sms")]
    [InlineData("whatsapp")]
    public async Task SendText_TransportFails_FaultsWithAggregateException(string client)
    {
        var restClient = new Mock<ITwilioRestClient>();
        restClient.SetupGet(c => c.AccountSid).Returns("ACtestaccount");
        restClient.Setup(c => c.RequestAsync(It.IsAny<Request>())).ThrowsAsync(new HttpRequestException("transport down"));

        var task = SendText(client, restClient.Object);
        var ex = await Assert.ThrowsAsync<AggregateException>(() => task);

        Assert.True(task.IsFaulted);
        Assert.IsType<HttpRequestException>(Assert.Single(ex.InnerExceptions));
    }
}
