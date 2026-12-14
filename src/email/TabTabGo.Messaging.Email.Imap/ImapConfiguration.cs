using TabTabGo.Messaging.Email;

namespace TabTabGo.Messaging.Email.Imap;

/// <summary>
/// The options of the IMAP client. It is an <see cref="EmailConfiguration"/> with a type of its own, so an application that registers
/// both IMAP and SMTP binds each to its own section and the two never merge.
/// </summary>
public class ImapConfiguration : EmailConfiguration
{
}
