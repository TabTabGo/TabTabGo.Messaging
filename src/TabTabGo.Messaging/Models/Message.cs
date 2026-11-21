using TabTabGo.Core.Entities;

namespace TabTabGo.Messaging.Models;

/// <summary>
/// A message of any channel. It is a Core <see cref="Entity"/> (audit columns, <see cref="IEntity.IsEnabled"/> and the
/// single extension bag <see cref="Entity.ExtraProperties"/>). Equality is <see cref="Id"/> plus <see cref="ReferenceNo"/>.
/// </summary>
public class Message : Entity, IEquatable<Message>
{
    /// <summary>Stable identifier, generated on construction.</summary>
    public Guid Id { get; set; }

    /// <summary>The subject or title.</summary>
    public string? Subject { get; set; }

    /// <summary>The system that produced the message.</summary>
    public string? Source { get; set; }

    /// <summary>The caller's reference number.</summary>
    public string? ReferenceNo { get; set; }

    /// <summary>The caller's reference type.</summary>
    public string? ReferenceType { get; set; }

    /// <summary>The body text.</summary>
    public string? Body { get; set; }

    /// <summary>How <see cref="Body"/> is encoded.</summary>
    public ContentType ContentType { get; set; }

    /// <summary>Every participant of the message; the role is <see cref="Participant.Type"/>.</summary>
    public ICollection<Participant>? Participants { get; set; }

    /// <summary>The channel of the message.</summary>
    public MessageType Type { get; set; }

    /// <summary>The delivery priority.</summary>
    public MessagePriority Priority { get; set; } = MessagePriority.Normal;

    /// <summary>The message this one replies to.</summary>
    public Message? ReplayTo { get; set; }

    /// <summary>The caller's status text.</summary>
    public string? Status { get; set; }

    /// <summary>The attachments.</summary>
    public ICollection<MessageFile>? Files { get; set; }

    /// <summary>Alias of <see cref="Entity.ExtraProperties"/> kept for 8.x callers; it is not serialised.</summary>
    [Obsolete("Use ExtraProperties.")]
    [Newtonsoft.Json.JsonIgnore]
    [System.Text.Json.Serialization.JsonIgnore]
    public IDictionary<string, object?>? Properties
    {
        get => ExtraProperties;
        set => ExtraProperties = value!;
    }

    /// <summary>
    /// The participants of type <see cref="ParticipantType.Sender"/>. The getter returns a new list (adding to it changes
    /// nothing; use <see cref="AddSender"/>); the setter replaces every sender.
    /// </summary>
    public ICollection<Sender>? Senders
    {
        get => Participants?.Where(p => p.Type == ParticipantType.Sender).Select(p => p as Sender ?? new Sender(p)).ToList();
        set => SetParticipants(value, ParticipantType.Sender);
    }

    /// <summary>
    /// The participants of type <see cref="ParticipantType.Recipient"/>. The getter returns a new list (adding to it changes
    /// nothing; use <see cref="AddRecipient"/>); the setter replaces every recipient.
    /// </summary>
    public ICollection<Recipient>? Recipients
    {
        get => Participants?.Where(p => p.Type == ParticipantType.Recipient).Select(p => p as Recipient ?? new Recipient(p)).ToList();
        set => SetParticipants(value, ParticipantType.Recipient);
    }

    /// <summary>Creates a message with a new <see cref="Id"/> and empty participant and file lists.</summary>
    public Message()
    {
        Id = Guid.NewGuid();
        Participants = new List<Participant>();
        Files = new List<MessageFile>();
    }

    /// <summary>Adds a sender.</summary>
    /// <param name="sender">The sender, added as given: a <see cref="Sender"/> is created with <see cref="ParticipantType.Sender"/>, and its type is not changed here.</param>
    public void AddSender(Sender sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        (Participants ??= new List<Participant>()).Add(sender);
    }

    /// <summary>Adds a recipient.</summary>
    /// <param name="recipient">The recipient, added as given: a <see cref="Recipient"/> is created with <see cref="ParticipantType.Recipient"/>, and its type is not changed here.</param>
    public void AddRecipient(Recipient recipient)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        (Participants ??= new List<Participant>()).Add(recipient);
    }

    /// <summary>Replaces every participant of <paramref name="type"/> with <paramref name="participants"/> (null removes them).</summary>
    protected void SetParticipants(IEnumerable<Participant>? participants, ParticipantType type)
    {
        if (Participants == null)
        {
            if (participants == null)
            {
                return;
            }

            Participants = new List<Participant>();
        }

        foreach (var existing in Participants.Where(p => p.Type == type).ToList())
        {
            Participants.Remove(existing);
        }

        if (participants == null)
        {
            return;
        }

        foreach (var incoming in participants.ToList())
        {
            Participants.Add(incoming);
        }
    }

    /// <inheritdoc />
    public bool Equals(Message? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return Id == other.Id
               && ReferenceNo == other.ReferenceNo;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj)) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj.GetType() != this.GetType()) return false;
        return Equals((Message)obj);
    }

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, ReferenceNo);
}

/// <summary>An email message.</summary>
public class EmailMessage : Message
{
    /// <summary>Creates a message of type <see cref="MessageType.Email"/>.</summary>
    public EmailMessage()
    {
        Type = MessageType.Email;
    }
}

/// <summary>A push notification message.</summary>
public class NotificationMessage : Message
{
    /// <summary>Creates a message of type <see cref="MessageType.Notification"/>.</summary>
    public NotificationMessage()
    {
        Type = MessageType.Notification;
    }
}

/// <summary>A conversation message.</summary>
public class ConversationMessage : Message
{
    /// <summary>Creates a message of type <see cref="MessageType.Conversation"/>.</summary>
    public ConversationMessage()
    {
        Type = MessageType.Conversation;
    }
}

/// <summary>An enquiry message.</summary>
public class EnquiryMessage : Message
{
    /// <summary>Creates a message of type <see cref="MessageType.Enquiry"/>.</summary>
    public EnquiryMessage()
    {
        Type = MessageType.Enquiry;
    }
}
