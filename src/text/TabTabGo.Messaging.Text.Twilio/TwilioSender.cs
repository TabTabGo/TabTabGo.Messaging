using Microsoft.Extensions.Logging;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using Twilio.Clients;
using Twilio.Exceptions;
using Twilio.Rest.Api.V2010.Account;

namespace TabTabGo.Messaging.Text.Twilio;

/// <summary>
/// Sends one message per recipient through one <see cref="ITwilioRestClient"/> and folds the outcomes: every recipient's task
/// captures its own success or failure (a provider exception never escapes as an <see cref="AggregateException"/>), a partial
/// success is returned with the failures counted, and a total failure is a sanitised <see cref="MessageException"/>.
/// The exception text carries the Twilio error code, the Sid and Twilio's error message, never the body or a number.
/// </summary>
internal static class TwilioSender
{
    private readonly record struct Outcome(string? Sid, string? Code, string? Detail);

    public static async Task<MessageResult> SendAsync(ITwilioRestClient client, IEnumerable<string> recipients,
        Func<string, CreateMessageOptions> build, string channel, ILogger logger, CancellationToken cancellationToken)
    {
        var tasks = recipients.Select(to => SendOne(client, build(to), channel, cancellationToken)).ToList();
        var outcomes = await Task.WhenAll(tasks).ConfigureAwait(false);

        var sids = outcomes.Where(o => o.Detail == null && o.Sid != null).Select(o => o.Sid!).ToList();
        var failures = outcomes.Where(o => o.Detail != null).ToList();
        foreach (var failure in failures)
        {
            // No body and no number in logs (they are often OTPs / personal data): sid, error code and counts only.
            logger.LogError("Twilio {Channel} send failed: Sid={Sid}, ErrorCode={ErrorCode}, Recipients={RecipientCount}",
                channel, failure.Sid ?? "none", failure.Code, outcomes.Length);
        }

        if (sids.Count == 0)
        {
            throw new MessageException(string.Join(Environment.NewLine, failures.Select(f => f.Detail)),
                failures.FirstOrDefault().Code ?? MessagingErrorCodes.TextSendFailed);
        }

        return new MessageResult
        {
            IdentifierToken = sids.ToArray(),
            Succeeded = true,
            Properties = new Dictionary<string, object>
            {
                ["failed"] = failures.Count,
                ["failedCodes"] = failures.Select(f => f.Code ?? string.Empty).ToArray(),
            },
        };
    }

    private static async Task<Outcome> SendOne(ITwilioRestClient client, CreateMessageOptions options, string channel, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var resource = await MessageResource.CreateAsync(options, client).WaitAsync(cancellationToken).ConfigureAwait(false);
            return resource.Status == MessageResource.StatusEnum.Failed
                ? new Outcome(resource.Sid, "TWILIO_" + (resource.ErrorCode?.ToString() ?? "UNKNOWN"),
                    $"Twilio {channel} failed: Sid={resource.Sid}, ErrorCode={resource.ErrorCode}, Message={resource.ErrorMessage}")
                : new Outcome(resource.Sid, null, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ApiException ex)
        {
            return new Outcome(null, "TWILIO_" + ex.Code, $"Twilio {channel} request failed: ApiException, ErrorCode={ex.Code}, Status={ex.Status}");
        }
        catch (Exception ex)
        {
            // Type name only: the text of a transport or provider exception can carry the number.
            return new Outcome(null, MessagingErrorCodes.TextSendFailed, $"Twilio {channel} request failed: {ex.GetType().Name}");
        }
    }
}
