using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text;

/// <summary>A text (SMS or WhatsApp) message.</summary>
public class TextMessage : Message
{
    /// <summary>Creates a message of type <see cref="MessageType.Text"/>.</summary>
    public TextMessage()
    {
        Type = MessageType.Text;
    }
}