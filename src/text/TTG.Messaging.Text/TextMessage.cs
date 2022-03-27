using TTG.Messaging.Enums;
using TTG.Messaging.Models;

namespace TTG.Messaging.Text;

public class TextMessage : Message
{
    public TextMessage()
    {
        Type = MessageType.Text;
    }
}