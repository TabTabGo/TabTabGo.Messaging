using System.Collections.Generic;
using System.IO;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Email
{
    /// <summary>Sends email. The overloads differ only in how the addresses and the sender are given; the sender defaults to the configured <c>FromEmail</c>.</summary>
    public interface IEmailMessagingClient : IMessageClient<EmailMessage>
    {
        /// <summary>Sends an email; the overloads differ only in how the addresses and the sender are given.</summary>
        Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default(CancellationToken));
        /// <summary>Sends an email; the overloads differ only in how the addresses and the sender are given.</summary>
        Task<MessageResult> SendEmail( IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default(CancellationToken));
        /// <summary>Sends an email; the overloads differ only in how the addresses and the sender are given.</summary>
        Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject, string body, bool isBodyHtml, CancellationToken cancellationToken = default(CancellationToken));
        /// <summary>Sends an email; the overloads differ only in how the addresses and the sender are given.</summary>
        Task<MessageResult> SendEmail(IEnumerable<MailAddress> to, string subject, string body, bool isBodyHtml, CancellationToken cancellationToken = default(CancellationToken));
        /// <summary>Sends an email; the overloads differ only in how the addresses and the sender are given.</summary>
        Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string>? cc, IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files, CancellationToken cancellationToken = default(CancellationToken));
        /// <summary>Sends an email; the overloads differ only in how the addresses and the sender are given.</summary>
        Task<MessageResult> SendEmail(IEnumerable<string> to, IEnumerable<string>? cc, IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files, CancellationToken cancellationToken = default(CancellationToken));
    }
}