using Newtonsoft.Json;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Pins the v8 behaviour of the models (unchanged from 6.x), enums and configuration defaults.</summary>
public class ModelTests : OfflineTest
{
    [Fact]
    public void Message_Constructor_SetsDefaults()
    {
        var message = new Message();

        Assert.NotEqual(Guid.Empty, message.Id);
        Assert.Empty(message.Participants);
        Assert.Empty(message.Files);
        Assert.Equal(MessagePriority.Normal, message.Priority);
    }

    [Theory]
    [InlineData(typeof(EmailMessage), MessageType.Email)]
    [InlineData(typeof(TextMessage), MessageType.Text)]
    [InlineData(typeof(NotificationMessage), MessageType.Notification)]
    [InlineData(typeof(ConversationMessage), MessageType.Conversation)]
    [InlineData(typeof(EnquiryMessage), MessageType.Enquiry)]
    public void MessageSubclasses_SetTheirType(Type type, MessageType expected) =>
        Assert.Equal(expected, ((Message)Activator.CreateInstance(type)!).Type);

    [Fact]
    public void Message_Equality_IsIdAndReferenceNo()
    {
        var a = new Message { ReferenceNo = "r" };
        var b = new Message { Id = a.Id, ReferenceNo = "r" };
        var c = new Message { Id = a.Id, ReferenceNo = "other" };

        Assert.True(a.Equals(b));
        Assert.True(a.Equals((object)b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.False(a.Equals(c));
        Assert.False(a.Equals((Message)null!));
        Assert.True(a.Equals((object)a));
        Assert.False(a.Equals((object)new EmailMessage { Id = a.Id, ReferenceNo = "r" }));
        Assert.False(a.Equals((object)"x"));
    }

    [Fact]
    public void Recipients_Set_AddsNewParticipants_AndMergesEqualOnes()
    {
        var message = new Message();
        message.Recipients = new List<Recipient> { new() { Email = "a@example.test" } };
        message.Recipients = new List<Recipient>
        {
            new() { Email = "a@example.test", Properties = new Dictionary<string, object> { ["k"] = 1 } },
            new() { Email = "b@example.test" },
        };

        Assert.Equal(2, message.Recipients.Count);
        Assert.Equal(1, message.Recipients.First().Properties["k"]);
    }

    [Fact]
    public void Senders_SetNull_RemovesThatType()
    {
        var message = new Message();
        message.Senders = new List<Sender> { new() { Email = "s@example.test" } };
        message.Recipients = new List<Recipient> { new() { Email = "r@example.test" } };

        message.Senders = null!;

        Assert.Empty(message.Senders);
        Assert.Single(message.Recipients);
    }

    [Fact]
    public void Recipients_AddToReturnedList_DoesNotMutate_V6Behaviour()
    {
        var message = new Message();

        message.Recipients.Add(new Recipient { Email = "x@example.test" });

        Assert.Empty(message.Recipients);
    }

    [Fact]
    public void Participant_Equality_UsesTypeNameEmailPhoneAndAccounts()
    {
        var a = new Participant { Type = ParticipantType.Recipient, DisplayName = "d", Email = "e", PhoneNumber = "p" };
        var b = new Participant { Type = ParticipantType.Recipient, DisplayName = "d", Email = "e", PhoneNumber = "p" };

        Assert.True(a.Equals(b));
        Assert.True(a.Equals((object)b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.False(a.Equals(new Participant { Type = ParticipantType.Sender, DisplayName = "d", Email = "e", PhoneNumber = "p" }));
        Assert.False(a.Equals((Participant)null!));
        Assert.False(a.Equals((object)new Recipient { DisplayName = "d", Email = "e", PhoneNumber = "p" }));
    }

    [Fact]
    public void MobileParticipant_DefaultsToExpo_AndIsARecipient()
    {
        var device = new MobileParticipant { Token = "t" };

        Assert.Equal("Expo", device.NotificationProvider);
        Assert.Equal(ParticipantType.Recipient, device.Type);
        Assert.Equal(ParticipantType.Sender, new Sender().Type);
    }

    [Fact]
    public void ParticipantComparer_ComparesByContent()
    {
        var comparer = new ParticipantComparer();
        var a = new Recipient { Email = "e" };
        var b = new Recipient { Email = "e" };

        Assert.True(comparer.Equals(a, b));
        Assert.True(comparer.Equals(a, a));
        Assert.False(comparer.Equals(a, null!));
        Assert.False(comparer.Equals(null!, a));
        Assert.False(comparer.Equals(a, new Sender { Email = "e" }));
        Assert.Equal(comparer.GetHashCode(a), comparer.GetHashCode(b));
    }

    [Fact]
    public void MessageFile_RoundTripsContentThroughStreams()
    {
        var file = new MessageFile { FileName = "a.txt" };
        file.SetStream(new MemoryStream(new byte[] { 1, 2, 3 }));

        Assert.Equal(new byte[] { 1, 2, 3 }, file.Content);
        using var stream = file.GetStream();
        Assert.Equal(3, stream.Length);
        Assert.NotNull(file.Properties);
    }

    [Fact]
    public void MessageFile_Content_IsNotSerialisedByNewtonsoft()
    {
        var json = JsonConvert.SerializeObject(new MessageFile { FileName = "a", Content = new byte[] { 9 } });

        Assert.DoesNotContain("\"Content\"", json);
    }

    [Fact]
    public void MessageResult_CarriesTokenAndProperties()
    {
        var result = new MessageResult { Succeeded = true, IdentifierToken = "id", Properties = new Dictionary<string, object> { ["a"] = 1 } };

        Assert.True(result.Succeeded);
        Assert.Equal("id", result.IdentifierToken);
        Assert.Equal(1, result.Properties["a"]);
    }

    [Fact]
    public void ImapModels_MapParticipantsAndAttachments()
    {
        var message = new ImapEmailMessage { MessageId = "m1", UniqueId = new UId { Id = 5, Validity = 7 }, Size = 10, AttachmentsCount = 1 };
        message.From = new List<Participant> { new Sender { Email = "f@example.test" } };
        message.To = new List<Recipient> { new() { Email = "t@example.test" } };
        var attachment = new ImapAttachment { ContentStream = new MemoryStream(new byte[] { 4, 5 }) };
        message.Attachments = new List<ImapAttachment> { attachment };

        Assert.Equal("m1", message.ReferenceNo);
        Assert.Equal("f@example.test", message.From.Single().Email);
        Assert.Equal("t@example.test", message.To.Single().Email);
        Assert.Equal(new byte[] { 4, 5 }, attachment.Content);
        Assert.Equal(5u, message.UniqueId.Id);
        Assert.Equal(0, new MailCount().Total);
        Assert.Empty(message.Cc);
        Assert.Empty(message.Bcc);
        Assert.Empty(message.ReplyTo);
    }

    [Fact]
    public void ImapMessage_CcSetter_WritesReplyToType_V6Bug()
    {
        // Pins the 6.x defect MSG-38 (fixed on v10): the setter passes ReplyTo.
        var message = new ImapEmailMessage();

        message.Cc = new List<Participant> { new() { Email = "cc@example.test", Type = ParticipantType.ReplyTo } };

        Assert.Empty(message.Cc);
        Assert.Single(message.ReplyTo);
    }

    [Fact]
    public void Enums_AreStable()
    {
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, Enum.GetValues<ContentType>().Select(v => (int)v).ToArray());
        Assert.Equal(5010, (int)MessageEvent.Sent);
        Assert.Equal(5040, (int)MessageEvent.Fail);
        Assert.Equal(5040, (int)MessageStatus.Failed);
        Assert.Equal(new[] { 0, 1, 2 }, Enum.GetValues<MessagePriority>().Select(v => (int)v).ToArray());
        Assert.Equal(31, (int)MessageType.Enquiry);
        Assert.Equal(10, (int)ParticipantType.ReplyTo);
    }

    [Fact]
    public void Configurations_HaveTheirDocumentedDefaults()
    {
        Assert.True(new EmailConfiguration().EnableSSL);
        Assert.False(new EmailConfiguration().Debug);
        var expo = new ExpoConfiguration();
        Assert.Equal("https://exp.host/--/api/v2/push/send", expo.PushUrl);
        Assert.Equal(60, expo.DefaultTtl);
        Assert.Equal(100, expo.MaxMessageSendPerRequest);
    }
}
