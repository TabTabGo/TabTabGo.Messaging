using System.Net;
using System.Net.Sockets;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Opens a socket on purpose, so it runs alone: the guard is process-wide and would flag parallel tests.</summary>
[CollectionDefinition("Sockets", DisableParallelization = true)]
public class SocketsCollection
{
}

[Collection("Sockets")]
public class TestKitTests
{
    [Fact]
    public void NetworkGuard_DetectsSocketConnect()
    {
        NetworkGuard.Start();
        NetworkGuard.Reset();

        using var client = new TcpClient();
        try { client.Connect(IPAddress.Loopback, 9); } catch (SocketException) { }

        Assert.Throws<InvalidOperationException>(NetworkGuard.AssertNoNetworkActivity);
        NetworkGuard.Reset();
    }

    [Fact]
    public async Task RecordedHttpMessageHandler_RecordsRequestAndReplaysFixture()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "accepted-202");
        using var http = new HttpClient(handler);

        var response = await http.PostAsync("https://api.example.test/v3/mail/send", new StringContent("{\"a\":1}"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("{\"a\":1}", request.Body);
    }

    [Fact]
    public async Task RecordedHttpMessageHandler_NoQueuedResponse_Throws()
    {
        using var http = new HttpClient(new RecordedHttpMessageHandler());

        await Assert.ThrowsAsync<InvalidOperationException>(() => http.GetAsync("https://api.example.test/"));
    }

    [Fact]
    public async Task RecordingMessageService_RecordsEvents()
    {
        var service = new RecordingMessageService<EmailMessage>();

        await service.UpdateStatus(MessageEvent.Draft, new EmailMessage());
        await service.UpdateStatus(MessageEvent.Sent, new EmailMessage());

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
        Assert.False(await service.Exists(Guid.NewGuid(), default));
    }
}
