using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.SendGrid.Tests;

/// <summary>Round-2 fixes of the SendGrid client: EmailConfiguration.Timeout is honoured, an empty error body still has a status.</summary>
public class SendGridRound2Tests : OfflineTest
{
    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    private static SendGridEmailMessagingClient Client(HttpMessageHandler handler, TimeSpan timeout)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan });
        var config = Options.Create(new SendGridConfiguration { ApiKey = "test-key", FromEmail = "from@example.test", Timeout = timeout });
        return new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance, config, null, factory.Object);
    }

    private static readonly MailAddress From = new("from@example.test");
    private static readonly MailAddress[] To = { new("to@example.test") };

    [Fact]
    public async Task Send_ServerNeverAnswers_FailsAfterTheConfiguredTimeout()
    {
        var client = Client(new HangingHandler(), TimeSpan.FromMilliseconds(200));

        var result = await client.SendEmail(From, To, null, null, "s", "b", false, null).WaitAsync(TimeSpan.FromSeconds(20));

        Assert.False(result.Succeeded);
        Assert.IsType<MessageException>(result.Exception);
        Assert.Equal(MessagingErrorCodes.EmailSendFailed, result.ErrorCode);
    }

    [Fact]
    public async Task Send_CallerCancels_StillPropagatesTheCancellation()
    {
        var client = Client(new HangingHandler(), TimeSpan.FromMinutes(5));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendEmail(From, To, null, null, "s", "b", false, null, cancellationToken: cts.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "400")]
    [InlineData(HttpStatusCode.Unauthorized, "401")]
    [InlineData(HttpStatusCode.BadGateway, "502")]
    public async Task Send_EmptyErrorBody_PutsTheStatusCodeInTheDetail(HttpStatusCode status, string code)
    {
        var handler = new RecordedHttpMessageHandler().Respond(status);
        var client = Client(handler, TimeSpan.FromSeconds(30));

        var result = await client.SendEmail(From, To, null, null, "s", "b", false, null);

        Assert.False(result.Succeeded);
        Assert.Contains(code, ((MessageException)result.Exception!).Detail);
    }
}
