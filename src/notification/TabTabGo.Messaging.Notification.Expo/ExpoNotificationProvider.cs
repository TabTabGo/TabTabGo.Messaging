using System.Globalization;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification.Expo;

/// <summary>
/// Expo push provider. Messages go out in batches of <see cref="ExpoConfiguration.MaxMessageSendPerRequest"/> through the named
/// <see cref="HttpClient"/> <see cref="HttpClientName"/> (a shared client for the process when no factory is registered). Every
/// device gets exactly one result, in the order the devices were given; a failed batch (transport, HTTP status, unreadable body,
/// fewer tickets than messages) fails every device of that batch. The caller's message and its properties are never modified.
/// </summary>
public class ExpoNotificationProvider : INotificationProvider
{
    /// <summary>Name of the <see cref="HttpClient"/> requested from <see cref="IHttpClientFactory"/>.</summary>
    public const string HttpClientName = "TabTabGo.Messaging.Notification.Expo";

    private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    private static readonly string[] ReservedKeys = { "category", "subtitle", "sound", "badge", "channelId", "expiration", "ttl" };

    private readonly ExpoConfiguration _configuration;
    private readonly Func<HttpClient> _httpClient;

    /// <inheritdoc />
    public string Provider => "Expo";

    /// <summary>Creates the provider with the shared HTTP client.</summary>
    public ExpoNotificationProvider(IOptions<ExpoConfiguration> configuration) : this(configuration, () => SharedHttpClient)
    {
    }

    /// <summary>Creates the provider over the named <see cref="HttpClient"/> of <paramref name="httpClientFactory"/>.</summary>
    public ExpoNotificationProvider(IOptions<ExpoConfiguration> configuration, IHttpClientFactory httpClientFactory)
        : this(configuration, () => httpClientFactory.CreateClient(HttpClientName))
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): supplies the HTTP transport.</summary>
    internal ExpoNotificationProvider(IOptions<ExpoConfiguration> configuration, Func<HttpClient> httpClientFactory)
    {
        _configuration = configuration.Value;
        _httpClient = httpClientFactory;
    }

    /// <inheritdoc />
    public async Task<IDictionary<MobileParticipant, MessageResult>> PushNotification(
        IEnumerable<MobileParticipant> users, NotificationMessage message,
        CancellationToken cancellationToken = default(CancellationToken))
    {
        var config = _configuration;
        var template = MapExpoMessage(message, config);
        // MSG-61: one list, in the caller's order, drives both the messages sent and the pairing of results with devices.
        var devices = users.ToList();
        var expoMessages = devices.Select(device => WithToken(template, device.Token!)).ToList();
        var batchSize = Math.Max(1, config.MaxMessageSendPerRequest);
        var results = new List<MessageResult>();
        for (var offset = 0; offset < expoMessages.Count; offset += batchSize)
        {
            var batch = expoMessages.Skip(offset).Take(batchSize).ToList();
            results.AddRange(await PushBatch(batch, config, cancellationToken).ConfigureAwait(false));
        }

        // MSG-31: Participant equality includes the device token, but the dictionary compares by reference so two entries of
        // one device list can never collide (the signature is unchanged).
        var byDevice = new Dictionary<MobileParticipant, MessageResult>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < devices.Count; i++)
        {
            byDevice[devices[i]] = results[i];
        }

        return byDevice;
    }

    private async Task<IReadOnlyList<MessageResult>> PushBatch(IList<JObject> messages, ExpoConfiguration config, CancellationToken cancellationToken)
    {
        var results = new List<MessageResult>();
        HttpResponseMessage? response = null;
        try
        {
            var client = _httpClient();
            using var content = new StringContent(new JArray(messages).ToString(), System.Text.Encoding.UTF8, "application/json");
            response = await client.PostAsync(config.PushUrl, content, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // MSG-61: a transport failure fails every message of the batch, so later results stay aligned.
            return Failed(messages.Count, "Expo request failed", ex, "EXPO_REQUEST_FAILED");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                // MSG-64: the status decides, whatever the body says.
                return Failed(messages.Count, $"Expo answered HTTP {(int)response.StatusCode}", null, "EXPO_HTTP_ERROR");
            }

            try
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var json = JObject.Parse(body);
                foreach (var error in json["errors"] ?? new JArray())
                {
                    results.Add(Failure(error["message"]?.ToString() ?? "Expo reported an error", error["code"]?.ToString()));
                }

                foreach (var item in json["data"] ?? new JArray())
                {
                    results.Add(item["status"]?.ToString() == "ok"
                        ? new MessageResult { IdentifierToken = item["id"]?.ToString(), Succeeded = true }
                        : Failure(item["message"]?.ToString() ?? "Expo reported an error", item["details"]?["error"]?.ToString()));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                // The connection broke, or timed out, while the body was read: this batch fails, earlier batches keep their results.
                return Failed(messages.Count, "Expo response body could not be read", ex, "EXPO_REQUEST_FAILED");
            }
            catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or InvalidCastException or InvalidOperationException)
            {
                // A gateway page (HTML), an unexpected shape (a "data" element that is not an object throws
                // InvalidOperationException from the indexer): no partial result is trustworthy.
                return Failed(messages.Count, "Expo response could not be read", ex, "EXPO_BAD_RESPONSE");
            }
        }

        // MSG-61: exactly one result per message, whatever Expo answered (a request-level {"errors":[...]} body carries fewer
        // entries than messages and would shift every later batch).
        if (results.Count != messages.Count)
        {
            var firstError = results.FirstOrDefault(r => r.Exception != null)?.Exception;
            var detail = results.Count == 0 ? "Expo returned no result" : $"Expo returned {results.Count} result(s) for {messages.Count} message(s)";
            return Failed(messages.Count, detail, firstError, "EXPO_BAD_RESPONSE");
        }

        return results;
    }

    private static MessageResult Failure(string message, string? code)
    {
        var safeCode = SafeCode(code);
        return new MessageResult
        {
            Succeeded = false,
            ErrorCode = safeCode,
            ErrorMessage = "The notification could not be delivered.",
            Exception = new MessageException(message, safeCode),
        };
    }

    // The provider's error code ends up in ErrorCode (and in logs): only a short identifier-like value is kept, after redaction;
    // anything else (text, a number, a token) becomes a fixed code.
    private static string? SafeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var redacted = new MessageException(code).Detail;
        return redacted.Length <= 64 && redacted.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? redacted : "EXPO_ERROR";
    }

    private static List<MessageResult> Failed(int count, string detail, Exception? cause, string code) =>
        Enumerable.Range(0, count).Select(_ => new MessageResult
        {
            Succeeded = false,
            ErrorCode = code,
            ErrorMessage = "The notification could not be delivered.",
            Exception = new MessageException(detail, MessageException.Sanitize(cause), code),
        }).ToList();

    private static JObject WithToken(JObject template, string token)
    {
        var clone = (JObject)template.DeepClone();
        clone["to"] = token;
        return clone;
    }

    /// <summary>
    /// Builds the Expo message (https://docs.expo.dev/push-notifications/sending-notifications/): title, body, priority
    /// (<c>default</c> / <c>normal</c> / <c>high</c>), <c>ttl</c> or <c>expiration</c> (a <c>ttl</c> wins at Expo, so the default
    /// <c>ttl</c> is left out when the message carries its own <c>expiration</c>), numeric <c>badge</c>, <c>sound</c>,
    /// <c>subtitle</c>, <c>_category</c>, <c>channelId</c>, and a <c>data</c> object with the remaining properties, the file names
    /// and a <c>message</c> block. The message's properties are only read.
    /// </summary>
    internal static JObject MapExpoMessage(NotificationMessage message, ExpoConfiguration config)
    {
        var properties = message.ExtraProperties ?? new Dictionary<string, object?>(); // a caller may have assigned null through the obsolete alias
        string? Text(string key) => properties.TryGetValue(key, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        long? Number(string key) => long.TryParse(Text(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

        var expo = new JObject
        {
            ["title"] = message.Subject,
            ["priority"] = message.Priority switch
            {
                MessagePriority.High => "high",
                MessagePriority.Low => "normal",
                _ => "default",
            },
            ["body"] = message.Body,
        };

        if (Text("category") is { } category) expo["_category"] = category;
        if (Text("subtitle") is { } subtitle) expo["subtitle"] = subtitle;
        if (Text("sound") is { } sound) expo["sound"] = sound;
        if (Number("badge") is { } badge) expo["badge"] = badge;
        if (Text("channelId") is { } channelId) expo["channelId"] = channelId;

        var ttl = Number("ttl");
        var expiration = Number("expiration");
        if (ttl != null)
        {
            expo["ttl"] = ttl;
        }
        else if (expiration == null && config.DefaultTtl != null)
        {
            expo["ttl"] = config.DefaultTtl;
        }

        if (expiration != null) expo["expiration"] = expiration;
        else if (config.DefaultExpiration != null) expo["expiration"] = config.DefaultExpiration;

        // The data the app receives: every property that is not an Expo field, the file names and the message block.
        var data = new JObject();
        foreach (var item in properties.Where(p => !ReservedKeys.Contains(p.Key, StringComparer.Ordinal)))
        {
            data[item.Key] = item.Value == null ? JValue.CreateNull() : JToken.FromObject(item.Value);
        }

        if (message.Files is { Count: > 0 })
        {
            data["files"] = JArray.FromObject(message.Files.Select(f => f.FileName).ToArray());
        }

        data["message"] = JObject.FromObject(new { title = message.Subject, body = message.Body });
        expo["data"] = data;
        return expo;
    }
}
