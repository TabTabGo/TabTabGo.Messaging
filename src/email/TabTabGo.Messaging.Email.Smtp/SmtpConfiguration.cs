using TabTabGo.Messaging.Email;

namespace TabTabGo.Messaging.Email.Smtp;

/// <summary>
/// The options of the SMTP client. It is an <see cref="EmailConfiguration"/> with a type of its own, so an application that registers
/// both SMTP and IMAP binds each to its own section and the two never merge.
/// </summary>
public class SmtpConfiguration : EmailConfiguration
{
}
