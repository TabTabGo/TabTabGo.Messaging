using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text;

/// <summary>Sends text messages (SMS, WhatsApp).</summary>
public interface ITextMessagingClient : IMessageClient<TextMessage>
{
    /// <summary>Sends <paramref name="body"/> to every number; <paramref name="from"/> overrides the configured sender.</summary>
    Task<MessageResult> SendText(IEnumerable<string> to, string body, ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
        string? from = null,  CancellationToken cancellationToken = default);
}