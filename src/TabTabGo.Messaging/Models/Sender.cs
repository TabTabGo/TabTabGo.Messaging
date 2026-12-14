namespace TabTabGo.Messaging.Models;

/// <summary>The sender of a message.</summary>
public class Sender : Participant
{
    /// <summary>Creates a participant of type <see cref="ParticipantType.Sender"/>.</summary>
    public Sender()
    {
        Type = ParticipantType.Sender;
    }

    /// <summary>Copies <paramref name="source"/> (for example a deserialised base-class participant) into a sender.</summary>
    /// <param name="source">The participant to copy.</param>
    public Sender(Participant source) : base(source, ParticipantType.Sender)
    {
    }
}
