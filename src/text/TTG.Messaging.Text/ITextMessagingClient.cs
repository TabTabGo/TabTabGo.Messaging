using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TTG.Messaging.Enums;
using TTG.Messaging.Models;

namespace TTG.Messaging.Text;

public interface ITextMessagingClient : IMessageClient<TextMessage>
{
    Task<MessageResult> SendText(IEnumerable<string> to, string body, ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>> files = null,
        string from = null,  CancellationToken cancellationToken = default);
}