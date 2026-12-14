using TabTabGo.Core.Entities;

namespace TabTabGo.Messaging.Models;

/// <summary>An attachment. <see cref="Content"/> is never serialised by either JSON engine.</summary>
public class MessageFile : Entity
{
    /// <summary>The file name.</summary>
    public string? FileName { get; set; }

    /// <summary>The file extension.</summary>
    public string? Extension { get; set; }

    /// <summary>The MIME content type.</summary>
    public string? ContentType { get; set; }

    /// <summary>Alias of <see cref="Entity.ExtraProperties"/> kept for 8.x callers; it is not serialised.</summary>
    [Obsolete("Use ExtraProperties.")]
    [Newtonsoft.Json.JsonIgnore]
    [System.Text.Json.Serialization.JsonIgnore]
    public IDictionary<string, object?>? Properties
    {
        get => ExtraProperties;
        set => ExtraProperties = value!;
    }

    /// <summary>The file bytes.</summary>
    [Newtonsoft.Json.JsonIgnore]
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? Content { get; set; }

    /// <summary>Opens <see cref="Content"/> for reading; an empty read-only stream when there is no content.</summary>
    public Stream GetStream() => new MemoryStream(Content ?? Array.Empty<byte>(), writable: false);

    /// <summary>
    /// Stores everything from the current position of <paramref name="stream"/> to its end. The stream needs neither
    /// <c>Length</c> nor seeking, and short reads are handled.
    /// </summary>
    /// <param name="stream">The source stream.</param>
    public void SetStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        Content = copy.ToArray();
    }
}
