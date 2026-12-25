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

Provider failures are reported in `MessageResult`; `SendMessage` throws `MessageException` in the cases listed in the
6.x behaviour (unchanged on v8).

## Limitations

v8 keeps the 6.x behaviour of the base client; the bug fixes (MSG-11, MSG-12 in 8.0.1; the rest on v10) are tracked in
the solution README.

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-11 a failed send now throws `MessageException` (`SEND_MESSAGE_EMAIL_FAILED`) with or without an `IMessageService`; MSG-12 `null` cc/bcc no longer throws in the `string` overload; `EmailConfiguration.AllowInvalidCertificates` added (default false).
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
