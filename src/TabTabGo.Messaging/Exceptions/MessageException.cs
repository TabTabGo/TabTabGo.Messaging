namespace TabTabGo.Messaging.Exceptions;

public class MessageException : Exception
{
    public string Code { get; set; }
    public MessageException(string message, string code = null) : base(message)
    {
        Code = code;
    }
}
