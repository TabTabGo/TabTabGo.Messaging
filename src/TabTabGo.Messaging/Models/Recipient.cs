namespace TabTabGo.Messaging.Models;

public class Recipient : Participant
{
    public Recipient()
    {
        Type = ParticipantType.Recipient;
    }
}