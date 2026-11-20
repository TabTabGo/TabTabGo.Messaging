namespace TabTabGo.Messaging.Models;

public class Recipient : Participant
{
    public Recipient(Participant source) => throw new NotImplementedException();

    public Recipient()
    {
        Type = ParticipantType.Recipient;
    }
}