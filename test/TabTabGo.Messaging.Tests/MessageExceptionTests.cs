using System.Text.Json;
using Newtonsoft.Json;
using TabTabGo.Core.Exceptions;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class MessageExceptionTests : OfflineTest
{
    private const string Leaky =
        "Twilio 21211: 'To' +971501234567 is invalid for body 'Your OTP is 482913' sent to alice@example.com";

    [Fact]
    public void MessageException_IsApiException()
    {
        var ex = new MessageException("x", "CODE");

        Assert.IsAssignableFrom<ApiException>(ex);
        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, ex.HttpStatusCode);
    }

    [Fact]
    public void MessageException_CodeAliasesErrorCode()
    {
        var ex = new MessageException("x", "CODE");

        Assert.Equal("CODE", ex.Code);
        Assert.Equal("CODE", ex.ErrorCode);

        ex.Code = "OTHER";

        Assert.Equal("OTHER", ex.ErrorCode);
    }

    [Fact]
    public void MessageException_WithInner_KeepsInnerAndRoot()
    {
        var inner = new InvalidOperationException("boom");

        var ex = new MessageException("failed", inner, "NOTIFICATION_FAILED");

        // The constructor replaces a raw inner exception with a redacted copy (type name, message, stack frames).
        Assert.IsType<TabTabGo.Messaging.Exceptions.SanitizedInnerException>(ex.InnerException);
        Assert.Contains("boom", ex.InnerException!.Message);
        Assert.Same(ex.InnerException, ex.RootException);
        var already = new MessageException("outer", new MessageException("inner", "C"), "D");
        Assert.IsType<MessageException>(already.InnerException);
    }

    [Theory]
    [InlineData("NOTIFICATION_FAILED")]
    [InlineData("NOTIFICATION_PROVIDERS_NOT_FOUND")]
    [InlineData("SEND_MESSAGE_EMAIL_FAILED")]
    [InlineData("MESSAGING_QUEUE_SEND_FAILED")]
    [InlineData("UNKNOWN_CODE")]
    [InlineData(null)]
    public void Message_CallerText_IsNeverExposed(string? code)
    {
        var ex = new MessageException(Leaky, code);

        Assert.DoesNotContain("971501234567", ex.Message);
        Assert.DoesNotContain("482913", ex.Message);
        Assert.DoesNotContain("alice", ex.Message);
        Assert.DoesNotContain("Twilio", ex.Message);
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void RenderedBody_CoreControllerShape_HasNoRecipientBodyOrProviderText()
    {
        var ex = new MessageException(Leaky, "NOTIFICATION_FAILED");

        // The shape Core's MinimalBaseApi writes for an ApiException: { Message, Code }.
        var body = System.Text.Json.JsonSerializer.Serialize(new { ex.Message, Code = ex.ErrorCode });

        AssertNoLeak(body);
        Assert.Contains("NOTIFICATION_FAILED", body);
    }

    [Fact]
    public void RenderedBody_WholeExceptionSerialisedByNewtonsoft_HasNoDetail()
    {
        var ex = new MessageException(Leaky, "NOTIFICATION_FAILED");

        // The legacy Core middleware serialises the exception object itself.
        var body = JsonConvert.SerializeObject(new { message = ex.Message, code = ex.ErrorCode, exception = ex });

        AssertNoLeak(body);
        Assert.DoesNotContain("Detail", body);
    }

    [Fact]
    public void RenderedBody_SystemTextJson_HasNoDetail()
    {
        var ex = new MessageException(Leaky, "NOTIFICATION_FAILED");

        var body = System.Text.Json.JsonSerializer.Serialize(ex, new JsonSerializerOptions { WriteIndented = false });

        AssertNoLeak(body);
    }

    [Fact]
    public void Detail_IsRedacted_AndAvailableInToStringForServerLogs()
    {
        var ex = new MessageException(Leaky, "NOTIFICATION_FAILED");

        Assert.Contains("[number]", ex.Detail);
        Assert.Contains("[email]", ex.Detail);
        Assert.DoesNotContain("971501234567", ex.ToString());
        Assert.DoesNotContain("alice@example.com", ex.ToString());
        Assert.Contains("Detail:", ex.ToString());
    }

    [Fact]
    public void ToString_NoDetail_HasNoDetailLine()
    {
        var ex = new MessageException(null!, "NOTIFICATION_FAILED");

        Assert.Equal(string.Empty, ex.Detail);
        Assert.DoesNotContain("Detail:", ex.ToString());
    }

    private static void AssertNoLeak(string body)
    {
        Assert.DoesNotContain("971501234567", body);
        Assert.DoesNotContain("482913", body);
        Assert.DoesNotContain("alice", body);
        Assert.DoesNotContain("Twilio", body);
    }
}
