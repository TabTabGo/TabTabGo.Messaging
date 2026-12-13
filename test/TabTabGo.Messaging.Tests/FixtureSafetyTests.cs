using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class FixtureSafetyTests : OfflineTest
{
    [Fact]
    public void Fixtures_ContainNoKeyShapedStrings()
    {
        var hits = FixtureSafety.FindKeyShapedStrings(Path.Combine(AppContext.BaseDirectory, "Fixtures"));

        Assert.Empty(hits);
    }

    [Fact]
    public void Scanner_FlagsKeyShapedStrings()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "bad.json"), "{\"k\":\"SG.abcdefghijklmnop.qrstuvwxyz012345\"}");

            Assert.NotEmpty(FixtureSafety.FindKeyShapedStrings(dir.FullName));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
