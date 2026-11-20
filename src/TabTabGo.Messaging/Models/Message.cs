namespace TabTabGo.Messaging.Models;

public class Message : IEquatable<Message>
{
    public Guid Id { get; set; }
    public string? Subject { get; set; }
    public string? Source { get; set; }
    public string? ReferenceNo { get; set; }
    public string? ReferenceType { get; set; }
    public string? Body { get; set; }
    public ContentType ContentType { get; set; }

    public ICollection<Participant>? Participants { get; set; }
    public MessageType Type { get; set; }
    public MessagePriority Priority { get; set; } = MessagePriority.Normal;
    public Message? ReplayTo { get; set; }
    public string? Status { get; set; }
    public ICollection<MessageFile>? Files { get; set; }
    public DateTimeOffset CreatedDate { get; set; }
    public DateTimeOffset? UpdatedDate { get; set; }
    
    [JsonExtensionData]
    public IDictionary<string, object>? Properties { get; set; }
    public ICollection<Sender>? Senders
    {
        get => Participants?.Where(p => p.Type == ParticipantType.Sender).Cast<Sender>().ToList();
        set => SetParticipants(value, ParticipantType.Sender);
    }

    public ICollection<Recipient>? Recipients
    {
        get => Participants?.Where(p => p.Type == ParticipantType.Recipient).Cast<Recipient>().ToList();
        set => SetParticipants(value, ParticipantType.Recipient);
    }

    public Message()
    {
        Id = Guid.NewGuid();
        Participants = new List<Participant>();
        Files = new List<MessageFile>();
    }

    /// <summary>Adds a sender.</summary>
    public void AddSender(Sender sender) => throw new NotImplementedException();

    /// <summary>Adds a recipient.</summary>
    public void AddRecipient(Recipient recipient) => throw new NotImplementedException();

    protected void SetParticipants(IEnumerable<Participant>? participants, ParticipantType type)
    {
        if (participants != null)
        {
            Participants ??= new List<Participant>();
            foreach (var p in participants)
            {
                var part = Participants.FirstOrDefault(sp => SameParticipant(p, sp));
                if (part != null)
                {
                    part.Properties = p.Properties;
                }
                else
                {
                    Participants.Add(p);
                }
            }
        }
        else
        {
            var partsToRemove = Participants!.Where(p => p.Type == type).ToList();
            foreach (var p in partsToRemove) Participants!.Remove(p);
        }
    }

    // Participant.Equals ignores a device token, so two devices of one user compare equal; a mobile device is the same
    // participant only when its token and provider match as well.
    private static bool SameParticipant(Participant incoming, Participant existing)
    {
        if (!incoming.Equals(existing))
        {
            return false;
        }

        return incoming is not MobileParticipant device
               || (existing is MobileParticipant other && device.Token == other.Token && device.NotificationProvider == other.NotificationProvider);
    }

    public bool Equals(Message? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return Id == other.Id
               && ReferenceNo == other.ReferenceNo;
    }

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj)) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj.GetType() != this.GetType()) return false;
        return Equals((Message) obj);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            var hashCode = Id.GetHashCode();
            hashCode = (hashCode * 397) ^ (ReferenceNo != null ? ReferenceNo.GetHashCode() : 0);
            return hashCode;
        }
    }
}

public class EmailMessage : Message
{
    public EmailMessage()
    {
        Type = MessageType.Email;
    }
}

public class NotificationMessage : Message
{
    public NotificationMessage()
    {
        Type = MessageType.Notification;
    }
}

public class ConversationMessage : Message
{
    public ConversationMessage()
    {
        Type = MessageType.Conversation;
    }
}

public class EnquiryMessage : Message
{
    public EnquiryMessage()
    {
        Type = MessageType.Enquiry;
    }
}