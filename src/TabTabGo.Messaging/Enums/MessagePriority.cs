namespace TabTabGo.Messaging.Enums;

// Summary:
//     Specifies the priority of a System.Net.Mail.MailMessage.

// so that user of this component doesn't have to explicitly refer System.Net.Mail
/// <summary>The delivery priority of a message, independent of the mail library.</summary>
public enum MessagePriority
{
    //
    // Summary:
    //     The email has normal priority.
    /// <summary>Normal priority.</summary>
    Normal = 0,

    //
    // Summary:
    //     The email has low priority.
    /// <summary>Low priority.</summary>
    Low = 1,

    //
    // Summary:
    //     The email has high priority.
    /// <summary>High priority.</summary>
    High = 2
}