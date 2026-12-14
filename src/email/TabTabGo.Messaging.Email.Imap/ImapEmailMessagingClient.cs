using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using MimeKit;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using System.Security.Cryptography.X509Certificates;
using System.Net.Security;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using System.Threading;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using ContentType = TabTabGo.Messaging.Enums.ContentType;
using MessagePriority = TabTabGo.Messaging.Enums.MessagePriority;

namespace TabTabGo.Messaging.Email.Imap
{
    public class ImapEmailMessagingClient : Email.BaseEmailMessagingClient
    {
        private IImapClient imapClient;
        private EmailConfiguration config;

        public ImapEmailMessagingClient(IOptions<EmailConfiguration> configuration, ILogger<ImapEmailMessagingClient> logger,
            IMessageService<Models.EmailMessage> messageService = null)
            : base(logger, configuration, messageService)
        {
            config = configuration.Value;
            imapClient = new ImapClient
            {
                ServerCertificateValidationCallback = this.CertificateValidator
            };
        }

        /// <summary>Test seam (InternalsVisibleTo): a fake MailKit client is used instead of the real one (spec rev 25, R112).</summary>
        internal ImapEmailMessagingClient(IOptions<EmailConfiguration> configuration, ILogger<ImapEmailMessagingClient> logger,
            IMessageService<Models.EmailMessage> messageService, IImapClient client)
            : base(logger, configuration, messageService)
        {
            // Does not chain to the public constructor, so no real ImapClient is created and dropped.
            config = configuration.Value;
            imapClient = client;
        }
        public async Task<List<ImapEmailMessage>> GetMessages(string folderName, bool downloadAttachments = true,
            int limit = 0, bool reverseOrder = true)
        {
            List<UniqueId> workingIds = null;
            var folder = GetFolder(folderName, true, FolderAccess.ReadOnly);
            var sortOrder = new List<OrderBy> {reverseOrder ? OrderBy.ReverseArrival : OrderBy.Arrival};
            var allIds = await folder.SortAsync(SearchQuery.All, sortOrder);
            if (allIds != null)
            {
                workingIds = limit > 0 ? allIds.Take(limit).ToList() : allIds.ToList();
            }

            var messages = new List<ImapEmailMessage>();
            if (workingIds != null && workingIds != null & workingIds.Count > 0)
            {
                var msgSummaryList = await folder.FetchAsync(workingIds,
                    MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.BodyStructure);

                foreach (var msgSummary in msgSummaryList)
                {
                    ImapEmailMessage msg = new ImapEmailMessage()
                    {
                        UniqueId = new UId() {Id = msgSummary.UniqueId.Id, Validity = msgSummary.UniqueId.Validity},
                        MessageId = msgSummary.Envelope.MessageId,
                        CreatedDate = msgSummary.Envelope.Date.HasValue
                            ? msgSummary.Envelope.Date.Value.ToUniversalTime()
                            : DateTime.UtcNow,
                        From = msgSummary.Envelope.From.Mailboxes.ToList().Select(mb => new Participant()
                            {DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.Sender}).ToList(),
                        Senders = msgSummary.Envelope.Sender.Mailboxes.ToList()
                            .Select(mb => new Sender() {DisplayName = mb.Name, Email = mb.Address}).ToList(),
                        ReplyTo = msgSummary.Envelope.ReplyTo.Mailboxes.ToList().Select(mb => new Participant
                            {DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.ReplyTo}).ToList(),
                        To = msgSummary.Envelope.To.Mailboxes.ToList().Select(mb => new Recipient()
                            {DisplayName = mb.Name, Email = mb.Address}).ToList(),
                        Cc = msgSummary.Envelope.Cc.Mailboxes.ToList().Select(mb => new Participant()
                            {DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.CarbonCopy}).ToList(),
                        Bcc = msgSummary.Envelope.Bcc.Mailboxes.ToList().Select(mb => new Participant
                                {DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.BlindCarbonCopy})
                            .ToList(),
                        Subject = msgSummary.Envelope.Subject,
                        Size = msgSummary.Size.GetValueOrDefault(),
                        ContentType = msgSummary.HtmlBody == null ? ContentType.Text : ContentType.Html,
                        AttachmentsCount = msgSummary.Attachments.Count(),
                    };

                    TextPart body;
                    if (msg.ContentType == ContentType.Html)
                        body = (TextPart) await folder.GetBodyPartAsync(msgSummary.UniqueId, msgSummary.HtmlBody);
                    else
                        body = (TextPart) await folder.GetBodyPartAsync(msgSummary.UniqueId, msgSummary.TextBody);

                    msg.Body = body.Text;

                    if (msg.AttachmentsCount > 0 && downloadAttachments)
                    {
                        msg.Attachments = new List<ImapAttachment>();
                        int attachmentsCount = 0;
                        foreach (var part in msgSummary.BodyParts)
                        {
                            if (part.IsAttachment)
                            {
                                attachmentsCount++;
                                ImapAttachment attachment = new ImapAttachment();
                                var msgAttachment = (MimePart) folder.GetBodyPart(msgSummary.UniqueId, part);
                                //bool attachmentIsMessage = msgAttachment is MessagePart;

                                if (string.IsNullOrEmpty(msgAttachment.FileName))
                                    //attachment.Name = attachmentIsMessage ? $"attachment{attachmentsCount}.eml" : $"attachment{attachmentsCount}";
                                    attachment.FileName = $"attachment{attachmentsCount}";
                                else
                                    attachment.FileName = msgAttachment.FileName;

                                using var cancel = new System.Threading.CancellationTokenSource();
                                using var stream = new MemoryStream();
                                attachment.ContentType = msgAttachment.ContentType.MimeType;
                                await msgAttachment.WriteToAsync(stream, cancel.Token);
                                attachment.ContentStream = stream;
                                msg.Attachments.Add(attachment);
                            }
                        }
                    }

                    messages.Add(msg);
                }
            }

            int msgCount = 0;

            _logger.LogDebug($"Got {messages.Count} messages...");
            _logger.LogDebug("#, ID/Validity, Attachments");

            foreach (var msg in messages)
            {
                msgCount++;

                // No addresses and no subject in logs: ids and counts only.
                _logger.LogDebug("{Count}, {Id}/{Validity}, {Attachments}", msgCount, msg.UniqueId.Id, msg.UniqueId.Validity, msg.AttachmentsCount);
            }

            return messages;
        }

        public MailCount GetMessagesCount(string folderName = null)
        {
            IMailFolder theFolder = GetFolder(folderName, true, FolderAccess.ReadOnly);
            if (theFolder == null)
                throw new Exception($@"Folder not found [{folderName}]");

            MailCount mailCount = new MailCount
            {
                Total = theFolder.Count,
                Recent = theFolder.Recent
            };

            return mailCount;
        }

        public async Task MoveMessages(UId[] uids, string from, string to)
        {
            var fromFolder = GetFolder(from, true, FolderAccess.ReadWrite);
            var toFolder = GetFolder(to, false);

            List<UniqueId> UniqueIds = new List<UniqueId>();
            foreach (UId uid in uids)
                UniqueIds.Add(new UniqueIdRange(uid.Validity, uid.Id, uid.Id).First());

            await fromFolder.MoveToAsync(UniqueIds, toFolder);

            _logger.LogDebug(
                $@"Moved {UniqueIds.Count} messages from {fromFolder.FullName} to {toFolder.FullName}. IDs = {string.Join(",", UniqueIds.Select(uid => uid.Id))} ");
        }

        private IMailFolder GetFolder(string folderName, bool open, FolderAccess folderAccess = FolderAccess.ReadWrite)
        {
            if (!imapClient.IsAuthenticated) Login(config.UserName, config.Password);

            IMailFolder wantedFolder = null;
            if (string.IsNullOrEmpty(folderName) ||
                string.Equals(folderName, "inbox", StringComparison.InvariantCultureIgnoreCase))
            {
                wantedFolder = imapClient.Inbox;
            }
            else
            {
                if ((imapClient.Capabilities & (ImapCapabilities.SpecialUse | ImapCapabilities.XList)) != 0)
                {
                    SpecialFolder specialFolder;

                    if (Enum.TryParse<SpecialFolder>(folderName, out specialFolder))
                        wantedFolder = imapClient.GetFolder(specialFolder);
                }

                if (wantedFolder == null)
                    wantedFolder = imapClient.GetFolder(imapClient.PersonalNamespaces[0]).GetSubfolders()
                        .FirstOrDefault(fldr =>
                            fldr.Name.Equals(folderName, StringComparison.InvariantCultureIgnoreCase));
            }

            if (!open) return wantedFolder;
            if (!wantedFolder.IsOpen)
                wantedFolder.Open(folderAccess);
            else
            {
                if (wantedFolder.Access != folderAccess)
                {
                    wantedFolder.Close();
                    wantedFolder.Open(folderAccess);
                }
            }

            return wantedFolder;
        }

        public void Login(string username = null, string password = null)
        {
            if (string.IsNullOrEmpty(username)) username = config.UserName;
            if (string.IsNullOrEmpty(password)) password = config.Password;

            if (!imapClient.IsConnected) Connect(config.Server, config.ServerPort, config.EnableSSL);

            try
            {
                imapClient.AuthenticationMechanisms.Remove("XOAUTH2");
                imapClient.Authenticate(username, password);
                WriteToConsole($@"Authenticated as {username}");
            }
            catch (Exception x)
            {
                throw new Exception($"Authentication failed. Error: {x}");
            }
        }

        public void Connect(string imapHostname, int port, bool useSSL)
        {
            try
            {
                imapClient.Connect(imapHostname, port, useSSL);
                WriteToConsole($@"Connected to {imapHostname}:{port}  ssl={useSSL}");
            }
            catch (Exception x)
            {
                throw new Exception(
                    $"Failed to connect to IMAP server {imapHostname} on port {port}, useSSL = {useSSL}. Error: {x}");
            }
        }

        /// <summary>Test seam (InternalsVisibleTo): a short MailKit timeout, in milliseconds.</summary>
        internal void SetTimeout(int milliseconds) => imapClient.Timeout = milliseconds;

        /// <summary>Test seam (InternalsVisibleTo): disconnects and disposes the underlying MailKit client.</summary>
        internal void Close()
        {
            try
            {
                if (imapClient.IsConnected) imapClient.Disconnect(true);
            }
            finally
            {
                imapClient.Dispose();
            }
        }

        internal bool CertificateValidator(object sender, X509Certificate certificate, X509Chain chain,
            SslPolicyErrors sslPolicyErrors)
        {
            // MSG-32: the system validation decides; AllowInvalidCertificates is an explicit opt-out.
            if (sslPolicyErrors == SslPolicyErrors.None)
            {
                return true;
            }

            if (!config.AllowInvalidCertificates)
            {
                return false;
            }

            _logger.LogWarning("IMAP server certificate has errors ({SslPolicyErrors}) and AllowInvalidCertificates is set: accepting it",
                sslPolicyErrors);
            return true;
        }

        private void WriteToConsole(string msg)
        {
            _logger.LogDebug(msg);
        }

        public override Task<MessageResult> SendEmail(System.Net.Mail.MailAddress from,
            IEnumerable<System.Net.Mail.MailAddress> to, IEnumerable<System.Net.Mail.MailAddress> cc,
            IEnumerable<System.Net.Mail.MailAddress> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            throw new NotImplementedException();
        }
    }
}