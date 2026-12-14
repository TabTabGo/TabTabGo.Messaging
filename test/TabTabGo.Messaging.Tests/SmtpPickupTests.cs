using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>
/// Spec rev 25, R111 / R112: every SMTP send overload through the internal client factory, delivering to a pickup folder (no
/// socket). With SSL on, System.Net.Mail refuses pickup delivery, which exercises the error path of the same send.
/// </summary>
public class SmtpPickupTests : OfflineTest
{
    private sealed class PickupFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ttg-smtp-" + Guid.NewGuid().ToString("N"));

        public PickupFolder() => Directory.CreateDirectory(Path);

        public string SingleMessage() => File.ReadAllText(Assert.Single(Directory.GetFiles(Path, "*.eml")));

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private static SmtpEmailMessagingClient Client(PickupFolder folder, bool enableSsl = false)
    {
        var client = new SmtpEmailMessagingClient(NullLogger<SmtpEmailMessagingClient>.Instance,
            Options.Create(new EmailConfiguration { Server = "smtp.example.test", FromEmail = "from@example.test", EnableSSL = enableSsl }));
        client.CreateSmtpClient = () => new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = folder.Path,
        };
        return client;
    }

    [Fact]
    public async Task SendEmail_Strings_DeliversWithTheConfiguredSsl()
    {
        using var folder = new PickupFolder();
        var client = Client(folder);

        var result = await client.SendEmail("from@example.test", new[] { "to@example.test" }, new[] { "cc@example.test" },
            new[] { "bcc@example.test" }, "Strings", "body", false, null!);

        Assert.True(result.Succeeded);
        Assert.Contains("Subject: Strings", folder.SingleMessage());
        Assert.Equal(25, client.Port);
    }

    [Fact]
    public async Task SendEmail_StringsWithReplyToAndSender_DeliversBothHeaders()
    {
        using var folder = new PickupFolder();

        var result = await Client(folder).SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "Reply", "body", true,
            null!, new[] { "reply@example.test" }, "sender@example.test", MessagePriority.High, enableSSL: false);

        Assert.True(result.Succeeded);
        var eml = folder.SingleMessage();
        Assert.Contains("Reply-To: reply@example.test", eml);
        Assert.Contains("Sender: sender@example.test", eml);
    }

    [Fact]
    public async Task SendEmail_WithCallbacks_SendsInTheBackground_AndReportsSuccessWithTheIdentifier()
    {
        using var folder = new PickupFolder();
        var completed = new TaskCompletionSource<MessageResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        var immediate = await Client(folder).SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "Callback",
            "body", false, null!, null!, null!, MessagePriority.Normal, r => completed.TrySetResult(r), r => completed.TrySetResult(r),
            "token-1", enableSSL: false);
        var reported = await completed.Task.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(immediate.Succeeded);
        Assert.True(reported.Succeeded);
        Assert.Equal("token-1", reported.IdentifierToken);
        Assert.Contains("Subject: Callback", folder.SingleMessage());
    }

    [Fact]
    public async Task SendEmail_MailAddressShortOverload_Delivers()
    {
        using var folder = new PickupFolder();

        var result = await Client(folder).SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") },
            "Short", "body", false);

        Assert.True(result.Succeeded);
        Assert.Contains("Subject: Short", folder.SingleMessage());
    }

    [Fact]
    public async Task SendEmail_SslWithPickupDelivery_FailsIntoTheResult_AndTheErrorCallback()
    {
        using var folder = new PickupFolder();
        MessageResult? reported = null;

        var result = await Client(folder, enableSsl: true).SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!,
            "Ssl", "body", false, null!, null!, null!, MessagePriority.Normal, null!, r => reported = r, "token-2", enableSSL: true);

        Assert.False(result.Succeeded);
        Assert.Equal("SEND_MESSAGE_EMAIL_FAILED", Assert.IsType<MessageException>(result.Exception).Code);
        Assert.False(reported!.Succeeded);
        Assert.Equal("token-2", reported.IdentifierToken);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }
}
