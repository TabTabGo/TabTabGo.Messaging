# TabTabGo.Messaging.Email

The email port (`IEmailMessagingClient`), `EmailConfiguration` and `BaseEmailMessagingClient`, which maps a
`Message` to a provider call and records status through an optional `IMessageService<EmailMessage>`.

## Install

```
dotnet add package TabTabGo.Messaging.Email
```

## Register

Register one provider package (`.Smtp` or `.SendGrid`) as `IEmailMessagingClient`.

## Configure

| Key | Meaning |
|---|---|
| `Server`, `ServerPort`, `EnableSSL` | relay host, port, TLS |
| `UserName`, `Password` | credentials (from your secret store) |
| `FromEmail`, `FromEmailDisplay` | default sender |
| `Security`, `AllowInvalidCertificates`, `Timeout` | TLS mode, certificate opt-out (default false), network timeout (30 s) |

## Use - write your own provider

Subclass `BaseEmailMessagingClient` and implement the abstract `SendEmail(...)` overload, as Techio's Microsoft Graph
sender does:

```csharp
public class GraphEmailSender : BaseEmailMessagingClient
{
    public GraphEmailSender(ILogger<BaseEmailMessagingClient> logger, IOptions<EmailConfiguration> options,
        IMessageService<EmailMessage> messageService = null) : base(logger, options, messageService) { }

    public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
        IEnumerable<MailAddress> cc, IEnumerable<MailAddress> bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal,
        CancellationToken cancellationToken = default) { /* call the provider */ }
}
```

## Errors

`SendEmail` reports a provider failure in `MessageResult`. `SendMessage` and `Broadcast` return `true` or throw `MessageException`
(`MESSAGING_NO_RECIPIENTS` 400, `MESSAGING_EMAIL_SEND_FAILED` 502), with or without an `IMessageService`; `Fail` is recorded once.
`UpdateMessage` throws `NotSupportedException`. The sender defaults to `FromEmail`; without either an `ArgumentException` is thrown.

## Limitations

No retry. `EmailConfiguration` gained `Security` (`Auto`, `None`, `StartTls`, `SslOnConnect`), `AllowInvalidCertificates` and `Timeout`.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-11 a failed send now throws `MessageException` (`SEND_MESSAGE_EMAIL_FAILED`) with or without an `IMessageService`; MSG-12 `null` cc/bcc no longer throws in the `string` overload; `EmailConfiguration.AllowInvalidCertificates` added (default false).
