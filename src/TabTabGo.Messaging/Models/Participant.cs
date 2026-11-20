using TabTabGo.Core.Entities;

namespace TabTabGo.Messaging.Models;

/// <summary>
/// A sender, recipient or other party of a message; <see cref="Type"/> sets the role. Equality compares the type, name,
/// address, number and the <em>content</em> of <see cref="Accounts"/>.
/// </summary>
public class Participant : Entity, IEquatable<Participant>
{
    /// <summary>The role of the participant.</summary>
    public ParticipantType Type { get; set; }

    /// <summary>The display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>The email address.</summary>
    public string? Email { get; set; }

    /// <summary>The phone number.</summary>
    public string? PhoneNumber { get; set; }

    /// <summary>Provider account names by provider.</summary>
    public IDictionary<string, string>? Accounts { get; set; }

    /// <summary>Alias of <see cref="Entity.ExtraProperties"/> kept for 8.x callers; it is not serialised.</summary>
    [Obsolete("Use ExtraProperties.")]
    [Newtonsoft.Json.JsonIgnore]
    [System.Text.Json.Serialization.JsonIgnore]
    public IDictionary<string, object?>? Properties
    {
        get => ExtraProperties;
        set => ExtraProperties = value!;
    }

    /// <summary>Creates an empty participant.</summary>
    public Participant()
    {
    }

    /// <summary>Copies the data of <paramref name="source"/> into a participant of <paramref name="type"/>.</summary>
    /// <param name="source">The participant to copy.</param>
    /// <param name="type">The role of the copy.</param>
    protected Participant(Participant source, ParticipantType type)
    {
        ArgumentNullException.ThrowIfNull(source);
        Type = type;
        DisplayName = source.DisplayName;
        Email = source.Email;
        PhoneNumber = source.PhoneNumber;
        Accounts = source.Accounts == null ? null : new Dictionary<string, string>(source.Accounts);
        foreach (var item in source.ExtraProperties)
        {
            ExtraProperties[item.Key] = item.Value;
        }
    }

    /// <inheritdoc />
    public virtual bool Equals(Participant? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return Type == other.Type && DisplayName == other.DisplayName && Email == other.Email &&
               PhoneNumber == other.PhoneNumber && AccountsEqual(Accounts, other.Accounts);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj)) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj.GetType() != this.GetType()) return false;
        return Equals((Participant)obj);
    }

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine((int)Type, DisplayName, Email, PhoneNumber, AccountsHash(Accounts));

    internal static bool AccountsEqual(IDictionary<string, string>? a, IDictionary<string, string>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a == null || b == null || a.Count != b.Count) return false;
        foreach (var item in a)
        {
            if (!b.TryGetValue(item.Key, out var value) || !string.Equals(item.Value, value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // Order-independent: two dictionaries with the same content hash alike.
    internal static int AccountsHash(IDictionary<string, string>? accounts)
    {
        if (accounts == null) return 0;
        var hash = 0;
        foreach (var item in accounts)
        {
            hash ^= HashCode.Combine(item.Key, item.Value);
        }

        return hash;
    }
}

/// <summary>
/// A recipient device of a push notification. Two devices of one user are different participants: equality includes
/// <see cref="Token"/> and <see cref="NotificationProvider"/>.
/// </summary>
public class MobileParticipant : Recipient
{
    /// <summary>The device push token.</summary>
    public string? Token { get; set; }

    /// <summary>The push provider that owns <see cref="Token"/>.</summary>
    public string NotificationProvider { get; set; } = "Expo";

    /// <inheritdoc />
    public override bool Equals(Participant? other) =>
        base.Equals(other) && other is MobileParticipant device && Token == device.Token &&
        string.Equals(NotificationProvider, device.NotificationProvider, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as Participant);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Token, NotificationProvider);
}

/// <summary>Compares participants by content (type, name, address, number and accounts).</summary>
public class ParticipantComparer : IEqualityComparer<Participant>
{
    /// <inheritdoc />
    public bool Equals(Participant? x, Participant? y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (ReferenceEquals(x, null)) return false;
        if (ReferenceEquals(y, null)) return false;
        if (x.GetType() != y.GetType()) return false;
        return x.Type == y.Type && x.DisplayName == y.DisplayName && x.Email == y.Email &&
               x.PhoneNumber == y.PhoneNumber && Participant.AccountsEqual(x.Accounts, y.Accounts);
    }

    /// <inheritdoc />
    public int GetHashCode(Participant obj) =>
        HashCode.Combine((int)obj.Type, obj.DisplayName, obj.Email, obj.PhoneNumber, Participant.AccountsHash(obj.Accounts));
}
