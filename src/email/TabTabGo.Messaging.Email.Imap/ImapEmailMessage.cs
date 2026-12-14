using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Text;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Email.Imap
{
    /// <summary>An email read from an IMAP mailbox.</summary>
    public class ImapEmailMessage : Message
    {
        /// <summary>The IMAP unique id of the message and the validity of the folder it came from.</summary>
        public UId? UniqueId { get; set; }

        /// <summary>The Message-Id header (stored in <c>ReferenceNo</c>).</summary>
        public string? MessageId
        {
            get => ReferenceNo;
            set => ReferenceNo = value;
        }

        /// <summary>The senders (From and Sender headers).</summary>
        public List<Participant>? From
        {
            get => Participants?.Where(p => p.Type == ParticipantType.Sender).ToList();
            set => SetParticipants(value, ParticipantType.Sender);
        }
        /// <summary>The Reply-To participants.</summary>
        public List<Participant>? ReplyTo
        {
            get => Participants?.Where(p => p.Type == ParticipantType.ReplyTo).ToList();
            set => SetParticipants(value, ParticipantType.ReplyTo);
        }

        /// <summary>The To recipients.</summary>
        public ICollection<Recipient>? To
        {
          get => Recipients; 
          set => Recipients = value;
        }
        /// <summary>The Cc participants.</summary>
        public List<Participant>? Cc
        {
            get => Participants?.Where(p => p.Type == ParticipantType.CarbonCopy).ToList();
            set => SetParticipants(value, ParticipantType.CarbonCopy);
        }
        /// <summary>The Bcc participants.</summary>
        public List<Participant>? Bcc
        {
            get => Participants?.Where(p => p.Type == ParticipantType.BlindCarbonCopy).ToList();
            set => SetParticipants(value, ParticipantType.BlindCarbonCopy);
        }

        /// <summary>The size of the message in bytes, when the server reports it.</summary>
        public long Size;
        /// <summary>The number of attachments, whether or not they were downloaded.</summary>
        public int AttachmentsCount;
        /// <summary>The downloaded attachments (null when downloading was disabled).</summary>
        public List<ImapAttachment>? Attachments {get; set;}
    }

    /// <summary>An IMAP unique id: the id and the UIDVALIDITY of its folder.</summary>
    public class UId
    {
        /// <summary>The unique id.</summary>
        public uint Id;
        /// <summary>The UIDVALIDITY of the folder; a different value means the ids were reassigned.</summary>
        public uint Validity;
    }

   

    /// <summary>An attachment read from an IMAP message; <c>Content</c> holds the decoded bytes.</summary>
    public class ImapAttachment :MessageFile
    {
        /// <summary>The content as a stream (reads and replaces <c>Content</c>).</summary>
        [JsonIgnore]
        public System.IO.Stream ContentStream
        {
            get => GetStream();
            set => SetStream(value);
        }
    }

    /// <summary>Message counts of a folder.</summary>
    public class MailCount
    {
        /// <summary>All messages in the folder.</summary>
        public int Total = 0;
        /// <summary>Messages flagged recent.</summary>
        public int Recent = 0;
    }
}
