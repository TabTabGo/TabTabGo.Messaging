namespace TabTabGo.Messaging.Models;

public class Participant : IEquatable<Participant>
{
    public ParticipantType Type { get; set; }
    public string? DisplayName { get; set; }
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public IDictionary<string, string>? Accounts { get; set; }

    [JsonExtensionData] public IDictionary<string, object> Properties { get; set; } = new Dictionary<string, object>();

    public bool Equals(Participant? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return Type == other.Type && DisplayName == other.DisplayName && Email == other.Email &&
               PhoneNumber == other.PhoneNumber && Equals(Accounts, other.Accounts);
    }

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj)) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj.GetType() != this.GetType()) return false;
        return Equals((Participant) obj);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            var hashCode = (int) Type;
            hashCode = (hashCode * 397) ^ (DisplayName != null ? DisplayName.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ (Email != null ? Email.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ (PhoneNumber != null ? PhoneNumber.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ (Accounts != null ? Accounts.GetHashCode() : 0);
            return hashCode;
        }
    }
}

public class MobileParticipant : Recipient
{
    public string? Token { get; set; }
    public string NotificationProvider { get; set; } = "Expo";
}

public class ParticipantComparer : IEqualityComparer<Participant>
{
    public bool Equals(Participant? x, Participant? y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (ReferenceEquals(x, null)) return false;
        if (ReferenceEquals(y, null)) return false;
        if (x.GetType() != y.GetType()) return false;
        return x!.Type == y!.Type && x.DisplayName == y.DisplayName && x.Email == y.Email &&
               x.PhoneNumber == y.PhoneNumber && Equals(x.Accounts, y.Accounts);
    }

    public int GetHashCode(Participant obj)
    {
        unchecked
        {
            var hashCode = (int) obj.Type;
            hashCode = (hashCode * 397) ^ (obj.DisplayName != null ? obj.DisplayName.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ (obj.Email != null ? obj.Email.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ (obj.PhoneNumber != null ? obj.PhoneNumber.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ (obj.Accounts != null ? obj.Accounts.GetHashCode() : 0);
            return hashCode;
        }
    }
}