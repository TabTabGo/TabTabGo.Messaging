namespace TabTabGo.Messaging.Models;

/// <summary>A recipient of a message.</summary>
public class Recipient : Participant
{
    /// <summary>Creates a participant of type <see cref="ParticipantType.Recipient"/>.</summary>
    public Recipient()
    {
        Type = ParticipantType.Recipient;
    }

    /// <summary>Copies <paramref name="source"/> (for example a deserialised base-class participant) into a recipient.</summary>
    /// <param name="source">The participant to copy.</param>
    public Recipient(Participant source) : base(source, ParticipantType.Recipient)
    {
    }
}
