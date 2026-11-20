using System.IO;

namespace TabTabGo.Messaging.Models;

public class MessageFile
{
    public string? FileName { get; set; }
    public string? Extension { get; set; }
    public string? ContentType { get; set; }
    [JsonExtensionData] 
    public IDictionary<string, object>? Properties { get; set; }
    [JsonIgnore]
    public byte[]? Content { get; set; }

    public Stream GetStream()
    {
        return new MemoryStream(Content!);
    }

    public void SetStream(Stream stream)
    {
        Content = new byte[stream.Length];
        stream.ReadExactly(Content, 0, Content.Length);
    }

    public MessageFile()
    {
        Properties = new Dictionary<string, object>();
    }
}