using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text;

public class TextMessage : Message
{
    public TextMessage()
    {
        Type = MessageType.Text;
    }
}