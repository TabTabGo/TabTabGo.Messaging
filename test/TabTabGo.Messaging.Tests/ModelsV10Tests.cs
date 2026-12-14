using System.Reflection;
using System.Text.Json;
using Newtonsoft.Json;
using TabTabGo.Core.Entities;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using Stj = System.Text.Json.JsonSerializer;

namespace TabTabGo.Messaging.Tests;

/// <summary>Models on the Core entity base and the model bugs MSG-01..MSG-10 (spec 6.3), B10-2, B10-8, B10-9, B10-15.</summary>
public class ModelsV10Tests : OfflineTest
{
    private static object? Extra(object entity) => entity.GetType().GetProperty("ExtraProperties")?.GetValue(entity);

    [Fact]
    public void Models_AreCoreEntities()
    {
        foreach (var model in new object[] { new Message(), new Participant(), new MessageFile() })
        {
            var entity = Assert.IsAssignableFrom<IEntity>(model);
            Assert.True(entity.IsEnabled);
            Assert.NotEqual(default, entity.CreatedDate);
        }

        Assert.IsAssignableFrom<Entity>(new Message());
    }

    [Fact]
    public void Message_UpdatedDate_IsNotNullable() =>
        Assert.Equal(typeof(DateTimeOffset), typeof(Message).GetProperty(nameof(Message.UpdatedDate))!.PropertyType);

    [Fact]
    public void Properties_And_ExtraProperties_AreTheSameInstance()
    {
        var message = new Message();
#pragma warning disable CS0618
        message.Properties = new Dictionary<string, object> { ["k"] = "v" };
        Assert.Same(message.Properties, Extra(message));
#pragma warning restore CS0618
    }

    [Fact]
    public void ExtraProperties_FlattenedBothEngines()
    {
        var message = new Message { Subject = "s" };
        ((IDictionary<string, object>)Extra(message)!)["custom"] = "x";

        var newtonsoft = JsonConvert.SerializeObject(message);
        var stj = Stj.Serialize(message);

        Assert.Contains("\"custom\":\"x\"", newtonsoft);
        Assert.Contains("\"custom\":\"x\"", stj);
        Assert.DoesNotContain("\"Properties\"", newtonsoft);
        Assert.DoesNotContain("\"Properties\"", stj);
        Assert.DoesNotContain("\"ExtraProperties\"", newtonsoft);
    }

    [Fact]
    public void Message_Stj_PropertiesFlattened_RoundTrip()
    {
        var back = Stj.Deserialize<Message>("{\"Subject\":\"s\",\"custom\":\"x\"}")!;
        var extra = (IDictionary<string, object>)Extra(back)!;
        Assert.Equal("s", back.Subject);
        Assert.True(extra.ContainsKey("custom"));
    }

    [Fact]
    public void MessageFile_Stj_ContentIgnored()
    {
        var file = new MessageFile { FileName = "a.txt", Content = new byte[] { 1, 2, 3 } };
        Assert.DoesNotContain("Content", Stj.Serialize(file).Replace("ContentType", string.Empty));
        Assert.DoesNotContain("\"Content\"", JsonConvert.SerializeObject(file));
    }

    [Fact]
    public void Senders_DeserializedParticipant_ReturnsSender()
    {
        var message = new Message();
        message.Participants!.Add(new Participant { Type = ParticipantType.Sender, Email = "a@example.test" });

        var sender = Assert.Single(message.Senders!);

        Assert.IsType<Sender>(sender);
        Assert.Equal("a@example.test", sender.Email);
    }

    [Fact]
    public void Recipients_BaseParticipant_NoCastException()
    {
        var message = new Message();
        message.Participants!.Add(new Participant { Type = ParticipantType.Recipient, Email = "b@example.test" });

        Assert.IsType<Recipient>(Assert.Single(message.Recipients!));
    }

    [Fact]
    public void Recipients_AddToReturnedList_DoesNotMutate()
    {
        var message = new Message();
        message.Recipients!.Add(new Recipient { Email = "lost@example.test" });
        Assert.Empty(message.Recipients!);
    }

    [Fact]
    public void AddRecipient_And_AddSender_Add()
    {
        var message = new Message();
        message.AddRecipient(new Recipient { Email = "r@example.test" });
        message.AddSender(new Sender { Email = "s@example.test" });

        Assert.Equal("r@example.test", Assert.Single(message.Recipients!).Email);
        Assert.Equal("s@example.test", Assert.Single(message.Senders!).Email);
    }

    [Fact]
    public void Recipients_Set_ReplacesExistingRecipients()
    {
        var message = new Message();
        message.Recipients = new List<Recipient> { new() { Email = "old@example.test" } };
        message.Senders = new List<Sender> { new() { Email = "keep@example.test" } };

        message.Recipients = new List<Recipient> { new() { Email = "new@example.test" } };

        Assert.Equal("new@example.test", Assert.Single(message.Recipients!).Email);
        Assert.Single(message.Senders!);
    }

    [Fact]
    public void Senders_SetNull_ParticipantsNull_NoThrow()
    {
        var message = new Message { Participants = null };
        message.Senders = null;
        Assert.Null(message.Participants);
    }

    [Fact]
    public void Equals_SameAccountsContent_True()
    {
        var a = new Participant { Email = "a@example.test", Accounts = new Dictionary<string, string> { ["k"] = "v" } };
        var b = new Participant { Email = "a@example.test", Accounts = new Dictionary<string, string> { ["k"] = "v" } };

        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.True(new ParticipantComparer().Equals(a, b));
        Assert.Equal(new ParticipantComparer().GetHashCode(a), new ParticipantComparer().GetHashCode(b));
        b.Accounts["k"] = "other";
        Assert.False(a.Equals(b));
    }

    [Fact]
    public void MobileParticipant_DifferentTokens_NotEqual()
    {
        var a = new MobileParticipant { Email = "u@example.test", Token = "t1" };
        var b = new MobileParticipant { Email = "u@example.test", Token = "t2" };
        var c = new MobileParticipant { Email = "u@example.test", Token = "t1" };
        var d = new MobileParticipant { Email = "u@example.test", Token = "t1", NotificationProvider = "Other" };

        Assert.False(a.Equals(b));
        Assert.True(a.Equals(c));
        Assert.Equal(a.GetHashCode(), c.GetHashCode());
        Assert.False(a.Equals(d));
    }

    [Fact]
    public void SetStream_NonSeekable_CopiesAll()
    {
        var file = new MessageFile();
        file.SetStream(new NonSeekableStream(new byte[] { 1, 2, 3, 4 }));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, file.Content);
    }

    [Fact]
    public void SetStream_PartialReads_CopiesAll()
    {
        var file = new MessageFile();
        file.SetStream(new NonSeekableStream(Enumerable.Range(0, 300).Select(i => (byte)i).ToArray(), chunk: 7));
        Assert.Equal(300, file.Content!.Length);
        Assert.Equal(unchecked((byte)299), file.Content[299]);
    }

    [Fact]
    public void SetStream_ReadsFromTheCurrentPosition()
    {
        var file = new MessageFile();
        var ms = new MemoryStream(new byte[] { 1, 2, 3 }) { Position = 1 };
        file.SetStream(ms);
        Assert.Equal(new byte[] { 2, 3 }, file.Content);
    }

    [Fact]
    public void GetStream_NullContent_Empty()
    {
        using var stream = new MessageFile().GetStream();
        Assert.Equal(0, stream.Length);
        Assert.False(stream.CanWrite);
    }

    [Fact]
    public void MessageResult_Serialize_NoException()
    {
        var result = new MessageResult { Succeeded = false, Exception = new InvalidOperationException("boom"), ErrorCode = "X", ErrorMessage = "failed" };

        Assert.DoesNotContain("boom", JsonConvert.SerializeObject(result));
        Assert.DoesNotContain("boom", Stj.Serialize(result));
        Assert.Contains("\"ErrorCode\":\"X\"", Stj.Serialize(result));
    }

    [Fact]
    public void Cc_SetNull_RemovesCcOnly()
    {
        var message = new Email.Imap.ImapEmailMessage();
        message.ReplyTo = new List<Participant> { new() { Type = ParticipantType.ReplyTo, Email = "r@example.test" } };
        message.Cc = new List<Participant> { new() { Type = ParticipantType.CarbonCopy, Email = "c@example.test" } };

        message.Cc = null;

        Assert.Empty(message.Cc!);
        Assert.Single(message.ReplyTo!);
    }

    [Theory]
    [InlineData("MESSAGING_NO_RECIPIENTS", 400)]
    [InlineData("MESSAGING_IMAP_FOLDER_NOT_FOUND", 404)]
    [InlineData("MESSAGING_EMAIL_SEND_FAILED", 502)]
    [InlineData("MESSAGING_TEXT_SEND_FAILED", 502)]
    [InlineData("NOTIFICATION_FAILED", 502)]
    [InlineData("MESSAGING_QUEUE_SEND_FAILED", 502)]
    [InlineData("NOTIFICATION_PROVIDERS_NOT_FOUND", 503)]
    [InlineData("MESSAGING_TIMEOUT", 503)]
    [InlineData("SOMETHING_ELSE", 500)]
    public void MessageException_StatusPerCode(string code, int status) =>
        Assert.Equal(status, (int)new MessageException("detail", code).HttpStatusCode);

    [Fact]
    public void MessagingErrorCodes_AreStable()
    {
        Assert.Equal("MESSAGING_EMAIL_SEND_FAILED", MessagingErrorCodes.EmailSendFailed);
        Assert.Equal("MESSAGING_TEXT_SEND_FAILED", MessagingErrorCodes.TextSendFailed);
        Assert.Equal("NOTIFICATION_FAILED", MessagingErrorCodes.NotificationFailed);
        Assert.Equal("NOTIFICATION_PROVIDERS_NOT_FOUND", MessagingErrorCodes.NotificationProvidersNotFound);
        Assert.Equal("MESSAGING_NO_RECIPIENTS", MessagingErrorCodes.NoRecipients);
        Assert.Equal("MESSAGING_IMAP_FOLDER_NOT_FOUND", MessagingErrorCodes.ImapFolderNotFound);
        Assert.Equal("MESSAGING_QUEUE_SEND_FAILED", MessagingErrorCodes.QueueSendFailed);
    }

    [Theory]
    [InlineData("Authorization: Basic dXNlcjpwYXNz", "dXNlcjpwYXNz")]
    [InlineData("header Basic dXNlcjpwYXNz failed", "dXNlcjpwYXNz")]
    [InlineData("authorization: basic QWxhZGRpbjpvcGVu", "QWxhZGRpbjpvcGVu")]
    public void Redact_BasicToken_WithoutDigitOrPadding_IsMasked(string input, string secret) =>
        Assert.DoesNotContain(secret, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_TheWordBasicInProse_IsKept() =>
        Assert.Equal("a Basic plan failed", MessageRedaction.Redact("a Basic plan failed"));
}
