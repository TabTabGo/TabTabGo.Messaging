namespace TabTabGo.Messaging.Exceptions;

/// <summary>The documented error codes of the messaging contract (ADR 0005).</summary>
public static class MessagingErrorCodes
{
    /// <summary>An email send failed.</summary>
    public const string EmailSendFailed = "MESSAGING_EMAIL_SEND_FAILED";

    /// <summary>A text send failed.</summary>
    public const string TextSendFailed = "MESSAGING_TEXT_SEND_FAILED";

    /// <summary>A push notification failed for every device.</summary>
    public const string NotificationFailed = "NOTIFICATION_FAILED";

    /// <summary>No notification provider handles the devices.</summary>
    public const string NotificationProvidersNotFound = "NOTIFICATION_PROVIDERS_NOT_FOUND";

    /// <summary>The message has no recipient of the channel's kind.</summary>
    public const string NoRecipients = "MESSAGING_NO_RECIPIENTS";

    /// <summary>The requested IMAP folder does not exist.</summary>
    public const string ImapFolderNotFound = "MESSAGING_IMAP_FOLDER_NOT_FOUND";

    /// <summary>The IMAP server could not be reached.</summary>
    public const string ImapConnectFailed = "MESSAGING_IMAP_CONNECT_FAILED";

    /// <summary>The IMAP login was refused.</summary>
    public const string ImapLoginFailed = "MESSAGING_IMAP_LOGIN_FAILED";

    /// <summary>A message could not be added to a queue.</summary>
    public const string QueueSendFailed = "MESSAGING_QUEUE_SEND_FAILED";
}
