using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Spec rev 25, R111: the model members the unit tier did not reach.</summary>
public class ModelMethodCoverageTests : OfflineTest
{
    [Fact]
    public void MessageFile_Properties_Set_IsReadBackThroughExtraProperties()
    {
        var properties = new Dictionary<string, object?> { ["k"] = "v" };

        var file = new MessageFile { Properties = properties };

        Assert.Same(properties, file.ExtraProperties);
    }

    [Fact]
    public void MobileParticipant_EqualsObject_ComparesTokenAndProvider()
    {
        var device = new MobileParticipant { Email = "sam@example.test", Token = "phone-1" };

        Assert.True(device.Equals((object)new MobileParticipant { Email = "sam@example.test", Token = "phone-1" }));
        Assert.False(device.Equals((object)new MobileParticipant { Email = "sam@example.test", Token = "tablet-1" }));
        Assert.False(device.Equals((object)new MobileParticipant { Email = "sam@example.test", Token = "phone-1", NotificationProvider = "Fcm" }));
        Assert.False(device.Equals((object)"sam@example.test"));
    }
}
