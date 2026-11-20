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
    public class ImapEmailMessage : Message
    {
        public UId? UniqueId { get; set; }

        public string? MessageId
        {
            get => ReferenceNo;
            set => ReferenceNo = value;
        }

        public List<Participant>? From
        {
            get => Participants?.Where(p => p.Type == ParticipantType.Sender).ToList();
            set => SetParticipants(value, ParticipantType.Sender);
        }
        public List<Participant>? ReplyTo
        {
            get => Participants?.Where(p => p.Type == ParticipantType.ReplyTo).ToList();
            set => SetParticipants(value, ParticipantType.ReplyTo);
        }

        public ICollection<Recipient>? To
        {
          get => Recipients; 
          set => Recipients = value;
        }
        public List<Participant>? Cc
        {
            get => Participants?.Where(p => p.Type == ParticipantType.CarbonCopy).ToList();
            set => SetParticipants(value, ParticipantType.CarbonCopy);
        }
        public List<Participant>? Bcc
        {
            get => Participants?.Where(p => p.Type == ParticipantType.BlindCarbonCopy).ToList();
            set => SetParticipants(value, ParticipantType.BlindCarbonCopy);
        }

        public long Size;
        public int AttachmentsCount;
        public List<ImapAttachment>? Attachments {get; set;}
    }

    public class UId
    {
        public uint Id;
        public uint Validity;
    }

   

    public class ImapAttachment :MessageFile
    {
        [JsonIgnore]
        public System.IO.Stream ContentStream
        {
            get => GetStream();
            set => SetStream(value);
        }
    }

    public class MailCount
    {
        public int Total = 0;
        public int Recent = 0;
    }
}
