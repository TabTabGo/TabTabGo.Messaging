namespace TabTabGo.Messaging.Models;

public class Sender : Participant
{
    public Sender(Participant source) => throw new NotImplementedException();

    public Sender()
    {
        Type = ParticipantType.Sender;
    }
}