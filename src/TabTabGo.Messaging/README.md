# TabTabGo.Messaging

Domain package of the TabTabGo messaging family: models (`Message`, `EmailMessage`, `NotificationMessage`, `ConversationMessage`, `EnquiryMessage`,
`Participant`, `Sender`, `Recipient`, `MobileParticipant`, `MessageFile`, `MessageResult`), enums, `MessageException` and
the ports `IMessageClient<T>` and `IMessageService<T>`. It is the only package that references `TabTabGo.Core`.

## Install

```
dotnet add package TabTabGo.Messaging
```

## Register

Nothing to register; provider packages implement the ports. Implement `IMessageService<TMessage>` in your host if you
want sends persisted (status `Draft` -> `Sent` / `Fail`).

## Configure

None.

## Use

```csharp
var message = new EmailMessage { Subject = "Hello", Body = "Hi", ContentType = ContentType.Text };
message.Recipients = new List<Recipient> { new Recipient { Email = "someone@example.com" } };
```

## Errors

`MessageException` derives from `TabTabGo.Core.Exceptions.ApiException`. `Code` is an alias of `ErrorCode`. The HTTP status follows the
code (400, 404, 502, 503; 500 otherwise); `MessagingErrorCodes` lists the codes. `Message` is generic; the redacted provider text is in `Detail`.

## Limitations

- `Message`, `Participant` and `MessageFile` are Core `Entity` types: `ExtraProperties` is the only extension bag (flattened by both JSON engines); `Properties` is an obsolete alias.
- `Senders` / `Recipients` getters return a new list: assign the property (it replaces every participant of that type) or use `AddSender` / `AddRecipient`.

## Changelog

- **11.0.0-rc.1** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - fixes MSG-11, MSG-12, MSG-27, MSG-31, MSG-32, MSG-43, MSG-53, MSG-55, MSG-60, MSG-61 (see the solution README). `MessageException`
  text and logs no longer carry message bodies, numbers, addresses or subjects, and secrets are masked: credential names (api key,
  access key, account key, private key, token, secret, password, passwd, pwd with any prefix; `sig`, `signature`, `<x>_sig`),
  `Authorization: Basic`, `Bearer`, Expo push tokens and SendGrid keys. A `<credential name>: <word>` phrase such as
  `signature: valid` is masked even when the word is not a secret; an unterminated quote is masked to the end of the line.
