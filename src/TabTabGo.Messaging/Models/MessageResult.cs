namespace TabTabGo.Messaging.Models;

public class MessageResult
{
    public object? IdentifierToken { get; set; }
    public bool Succeeded { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public Exception? Exception { get; set; }
    
    [JsonExtensionData]
    public IDictionary<string, object>? Properties { get; set; }
}