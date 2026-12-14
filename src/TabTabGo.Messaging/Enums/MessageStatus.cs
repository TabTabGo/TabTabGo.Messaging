namespace TabTabGo.Messaging.Enums
{
    public enum MessageStatus
    {
        Writing = 5001,
        Draft= 5005,
        Sent = 5010,
       
        Failed =5040,
        AwaitingReceiving = 5051,
        Received = 5055,
        Updated = 5060,
        Deleted = 5070,
        Read = 5080

    }
}