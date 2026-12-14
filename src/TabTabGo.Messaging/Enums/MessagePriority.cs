namespace TabTabGo.Messaging.Enums;

// Summary:
//     Specifies the priority of a System.Net.Mail.MailMessage.

// so that user of this component doesn't have to explicitly refer System.Net.Mail
public enum MessagePriority
{
    //
    // Summary:
    //     The email has normal priority.
    Normal = 0,

    //
    // Summary:
    //     The email has low priority.
    Low = 1,

    //
    // Summary:
    //     The email has high priority.
    High = 2
}