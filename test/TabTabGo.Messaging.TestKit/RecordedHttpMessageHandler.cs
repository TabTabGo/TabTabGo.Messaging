using System.Net;
using System.Text;
using System.Text.Json;

namespace TabTabGo.Messaging.TestKit;

/// <summary>One request seen by <see cref="RecordedHttpMessageHandler"/>.</summary>
public sealed record RecordedRequest(HttpMethod Method, Uri? Uri, IReadOnlyDictionary<string, string> Headers, string? Body);

/// <summary>
/// Test double for an <see cref="HttpClient"/> transport: records every request (method, URL, headers, body) and
/// replays responses from a queue or from a fixture under <c>Fixtures/&lt;provider&gt;/&lt;case&gt;.json</c>.
/// Never touches the network.
/// </summary>
public sealed class RecordedHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<object> _responses = new();
    private readonly List<RecordedRequest> _requests = new();

    /// <summary>The requests seen so far, in order.</summary>
    public IReadOnlyList<RecordedRequest> Requests => _requests;

    /// <summary>Queues a response with the given status and body.</summary>
    public RecordedHttpMessageHandler Respond(HttpStatusCode status, string? body = null, string mediaType = "application/json")
    {
        var response = new HttpResponseMessage(status);
        if (body != null)
        {
            response.Content = new StringContent(body, Encoding.UTF8, mediaType);
        }

        _responses.Enqueue(response);
        return this;
    }

    /// <summary>Queues a prepared response (for example one whose content throws while it is read).</summary>
    public RecordedHttpMessageHandler Respond(HttpResponseMessage response)
    {
        _responses.Enqueue(response);
        return this;
    }

    /// <summary>Queues a transport failure: the request throws instead of returning a response.</summary>
    public RecordedHttpMessageHandler Throw(Exception error)
    {
        _responses.Enqueue(error);
        return this;
    }

    /// <summary>Queues the response described by a fixture file: <c>{ "status": 202, "body": "..." }</c>.</summary>
    public RecordedHttpMessageHandler RespondFromFixture(string provider, string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", provider, name + ".json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var status = (HttpStatusCode)doc.RootElement.GetProperty("status").GetInt32();
        var body = doc.RootElement.TryGetProperty("body", out var b) ? b.GetString() : null;
        return Respond(status, body);
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value));
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Add(new RecordedRequest(request.Method, request.RequestUri, headers, body));

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("RecordedHttpMessageHandler has no queued response for " + request.RequestUri);
        }

        var next = _responses.Dequeue();
        if (next is Exception error)
        {
            throw error;
        }

        return (HttpResponseMessage)next;
    }
}
