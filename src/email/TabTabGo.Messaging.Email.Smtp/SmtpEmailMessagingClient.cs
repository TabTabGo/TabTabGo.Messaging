using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using System.Threading.Tasks;
using System.Net;
using System.Net.Mail;
using System.Threading;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Email.Smtp
{
    public class SmtpEmailMessagingClient : BaseEmailMessagingClient
    {
        public Action<MessageResult> successCallback { get; set; }
        public Action<MessageResult> errorCallback { get; set; }

        public string Host { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public int Port { get; set; }
        public bool UseAuthentication { get; set; }

        /// <summary>Test seam (InternalsVisibleTo): creates the client for each send; tests deliver to a pickup folder (spec rev 25, R112).</summary>
        internal Func<SmtpClient> CreateSmtpClient { get; set; } = () => new SmtpClient();

        public SmtpEmailMessagingClient(ILogger<SmtpEmailMessagingClient> logger, IOptions<EmailConfiguration> configuration,
            IMessageService<EmailMessage> messageService = null)
            : base(logger, configuration, messageService)
        {
            SetEmailConfiguration(configuration.Value);
        }

        private void SetEmailConfiguration(EmailConfiguration configuration)
        {
            this.Host = configuration.Server;
            this.Port = configuration.ServerPort;
            this.Username = configuration.UserName;
            this.Password = configuration.Password;
            this.UseAuthentication = true;
        }

        public override Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, CancellationToken cancellationToken = default)
        {
            return SendEmail(from, to, cc, bcc, subject, body, isBodyHtml, files,
                null, //replyTo
                null, //sender
                MessagePriority.Normal,
                _configuration.EnableSSL, //don't use ssl by default in the original interface
                cancellationToken);
        }

        public Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc,
            string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>> files,
            IEnumerable<string> replyTo, string sender, MessagePriority priority, bool enableSSL = true,
            CancellationToken cancellationToken = default)
        {
            return SendEmailInternal(from, to, cc, bcc, subject, body, isBodyHtml, files, replyTo, sender, priority,
                null, // success callback
                null, // error callback
                null, // identifier
                enableSSL, cancellationToken);
        }

        public Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc,
            string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>> files,
            IEnumerable<string> replyTo, string sender, MessagePriority priority,
            Action<MessageResult> OnSuccess, Action<MessageResult> OnError, object identifierToken,
            bool enableSSL = true, CancellationToken cancellationToken = default)
        {
            return SendEmailInternal(from, to, cc, bcc, subject, body, isBodyHtml, files, replyTo, sender, priority,
                OnSuccess, OnError, identifierToken, enableSSL, cancellationToken);
        }

        /// <summary>
        /// Sent simple email without tracking
        /// </summary>
        /// <param name="from"></param>
        /// <param name="to"></param>
        /// <param name="subject"></param>
        /// <param name="body"></param>
        /// <param name="isBodyHtml"></param>
        /// <returns></returns>
        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject,
            string body, bool isBodyHtml, CancellationToken cancellationToken = default)
        {
            return SendEmailInternal(from
                , to
                , null
                , null
                , subject
                , body
                , isBodyHtml
                , null
                , null
                , null
                , MessagePriority.Normal
                , null // success callback
                , null // error callback
                , null // identifier
                , _configuration.EnableSSL, cancellationToken);
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress> cc, IEnumerable<MailAddress> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal,
            CancellationToken cancellationToken = default)
        {
            return SendEmailInternal(from
                , to
                , cc
                , bcc
                , subject
                , body
                , isBodyHtml
                , files
                , null
                , null
                , messagePriority
                , null // success callback
                , null // error callback
                , null // identifier
                , _configuration.EnableSSL, cancellationToken);
        }

        private Task<MessageResult> SendEmailInternal(string from, IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc,
            string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>> files,
            IEnumerable<string> replyTo, string sender, MessagePriority priority,
            Action<MessageResult> OnSuccess, Action<MessageResult> OnError, object identifierToken, bool enableSSL,
            CancellationToken cancellationToken = default)
        {
            return SendEmailInternal(
                new MailAddress(from)
                , to.Select(e => new MailAddress(e))
                , cc?.Select(e => new MailAddress(e))
                , bcc?.Select(e => new MailAddress(e))
                , subject
                , body
                , isBodyHtml
                , files
                , replyTo
                , sender
                , priority
                , OnSuccess
                , OnError
                , identifierToken
                , enableSSL
                , cancellationToken);
        }

        private async Task<MessageResult> SendEmailInternal(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress> cc, IEnumerable<MailAddress> bcc,
            string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>> files,
            IEnumerable<string> replyTo, string sender, MessagePriority priority,
            Action<MessageResult> OnSuccess, 
            Action<MessageResult> OnError,
            object identifierToken, bool enableSSL, CancellationToken cancellationToken = default)
        {
            successCallback = OnSuccess;
            errorCallback = OnError;

            var result = new MessageResult {IdentifierToken = identifierToken, Succeeded = true};

            try
            {
                if (Port == 0)
                {
                    if (enableSSL)
                        Port = 587; //default SMTP port for StartTLS (Explicit SSL/ TLS)
                    else
                        Port = 25; //default SMTP port no SSL

                    //Note: System.Net.Mail doesn't support Implicit SSL which has default port 465
                }

                SmtpClient smtpClient = CreateSmtpClient();
                if (UseAuthentication)
                {
                    NetworkCredential credentials = new NetworkCredential(Username, Password);
                    smtpClient.UseDefaultCredentials = false;
                    smtpClient.Credentials = credentials;
                }

                smtpClient.Host = Host;
                smtpClient.Port = Port;
                smtpClient.EnableSsl = enableSSL;

                var emailmsg = new MailMessage();
                emailmsg.From = from;
                emailmsg.Subject = subject;
                emailmsg.Body = body;
                emailmsg.IsBodyHtml = isBodyHtml;
                emailmsg.Priority = (System.Net.Mail.MailPriority) priority;

                if (!string.IsNullOrEmpty(sender))
                    emailmsg.Sender = new MailAddress(sender);

                if (replyTo?.Count() > 0)
                {
                    foreach (string recipient in replyTo)
                        emailmsg.ReplyToList.Add(new MailAddress(recipient));
                }

                if (to?.Count() > 0)
                {
                    foreach (var recipient in to)
                        emailmsg.To.Add(recipient);
                }

                if (cc?.Count() > 0)
                {
                    foreach (var recipient in cc)
                        emailmsg.CC.Add(recipient);
                }

                if (bcc?.Count() > 0)
                {
                    foreach (var recipient in bcc)
                        emailmsg.Bcc.Add(recipient);
                }

                if (files?.Count() > 0)
                {
                    foreach (var file in files)
                    {
                        emailmsg.Attachments.Add(CreateAttachment(file.Value, file.Key));
                    }
                }

                if (successCallback != null || errorCallback != null)
                {
                    smtpClient.SendCompleted += SendComplete;
                    smtpClient.SendAsync(emailmsg, identifierToken);
                }
                else
                {
                    await smtpClient.SendMailAsync(emailmsg);
                }
            }
            catch (Exception x)
            {
                //TODO Add TTG error handler number
                result.Succeeded = false;
                // A MessageException (redacted Detail, redacted inner copy): a caller that logs result.Exception cannot leak an address or a server reply.
                result.Exception = new MessageException($"Failed to send email. {x.GetType().Name}: {x.Message}", x, "SEND_MESSAGE_EMAIL_FAILED");
                RaiseError(((MessageException) result.Exception).Detail, result.IdentifierToken);
            }

            //while calling async, ignore this result, and use the one supplied in OnSuccess/OnError callbacks
            return result;
        }


        internal static Attachment CreateAttachment(Stream inputStream, string filename)
        {
            if (!inputStream.CanSeek)
                throw new Exception($@"Attachment stream {filename} is not ""Seekable"".");
            else
                inputStream.Position = 0;

            MemoryStream ms = new MemoryStream();
            inputStream.CopyTo(ms);
            ms.Seek(0, SeekOrigin.Begin);

            var mediaType = MimeKit.MimeTypes.GetMimeType(filename); // falls back to application/octet-stream

            Attachment att = new Attachment(ms, filename, mediaType);
            return att;
        }

        private void RaiseError(string message, object identifierToken)
        {
            if (errorCallback != null)
            {
                var result = new MessageResult()
                {
                    IdentifierToken = identifierToken,
                    Succeeded = false,
                    Exception = new MessageException(message, "SEND_MESSAGE_EMAIL_FAILED") // the text is redacted by the exception
                };
                errorCallback.Invoke(result);
            }
        }

        private void SendComplete(object sender, System.ComponentModel.AsyncCompletedEventArgs e)
        {
            var result = new MessageResult()
            {
                IdentifierToken = e.UserState,
                Succeeded = true,
                Exception = null
            };

            if ((e.Cancelled || e.Error != null) && errorCallback != null)
            {
                result.Succeeded = false;
                result.Exception = MessageException.Sanitize(e.Error);

                if (errorCallback != null)
                    errorCallback.Invoke(result);
            }
            else
            {
                if (successCallback != null)
                    successCallback.Invoke(result);
            }
        }
    }
}