using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text;

public abstract class BaseTextMessagingClient : ITextMessagingClient
{
    protected readonly ILogger<BaseTextMessagingClient> _logger;
    protected readonly IMessageService<TextMessage>? _messageService;

    public BaseTextMessagingClient(ILogger<BaseTextMessagingClient> logger,
        IMessageService<TextMessage>? messageService = null)

    {
        _logger = logger;
        _messageService = messageService;
    }

    public abstract Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
        ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
        string? from = null, CancellationToken cancellationToken = default);

    public virtual async Task<bool> SendMessage(TextMessage message,
        CancellationToken cancellationToken = default(CancellationToken))
    {
        var from = message.Senders!.FirstOrDefault();
        if (_messageService != null)
        {
            message = await _messageService.Create(message, cancellationToken);
        }

        try
        {
            var result = await SendText(
                message.Recipients!.Select(p => p.PhoneNumber!)
                , message.Body!
                , message.ContentType
                , message.Files?.Select(p => new KeyValuePair<string, Stream>(p.FileName!, p.GetStream())).ToList()
                , from?.PhoneNumber
            );

            if (_messageService != null)
            {
                await _messageService.UpdateStatus(MessageEvent.Sent , message,
                    cancellationToken);
            }

            _logger.LogTrace(
                $"Message {message.Id} and RefNo: {message.ReferenceNo} sent to {message.Recipients!.Count} recipients");
            return true;
        }
        catch (Exception ex)
        {
            // A provider exception can carry the number or the body: log only its type and error code, never the exception object.
            _logger.LogError("Error sending message {MessageId} to {RecipientCount} recipients: {ExceptionType} {ErrorCode}",
                message.Id, message.Recipients!.Count, ex.GetType().Name, (ex as TabTabGo.Core.Exceptions.ApiException)?.ErrorCode);
            if (_messageService != null)
            {
                await _messageService.UpdateStatus(MessageEvent.Fail, message, cancellationToken);
            }

            return false;
        }
    }

    public virtual Task<bool> UpdateMessage(Guid messageId, TextMessage message,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public virtual Task<bool> Broadcast(TextMessage message, bool saveMessage = true,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}