using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.Imap.Tests;

/// <summary>FR-17: <c>AddTabTabGoImapEmail</c>.</summary>
public class ImapRegistrationTests : OfflineTest
{
    [Fact]
    public void AddTabTabGoImapEmail_Section_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoImapEmail(DiHelper.Section(("Server", "imap.example.test"), ("ServerPort", "993"), ("UserName", "u"), ("Password", "p"))));
        using var scope = provider.CreateScope();

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.IsType<ImapClientFactory>(provider.GetRequiredService<IImapClientFactory>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ImapEmailMessagingClient>());
    }

    [Fact]
    public void AddTabTabGoImapEmail_Action_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoImapEmail(o => { o.Server = "h"; o.UserName = "u"; o.Password = "p"; }));

        Assert.Empty(DiHelper.StartupFailures(provider));
    }

    [Theory]
    [InlineData("Server")]
    [InlineData("UserName")]
    [InlineData("Password")]
    public void MissingRequiredOption_FailsStartupValidation(string missing)
    {
        var all = new Dictionary<string, string?> { ["Server"] = "h", ["UserName"] = "u", ["Password"] = "p" };
        all.Remove(missing);
        using var provider = DiHelper.Provider(s => s.AddTabTabGoImapEmail(DiHelper.Section(all.Select(kv => (kv.Key, kv.Value)).ToArray())));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains(missing));
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:00:01")]
    public void NonPositiveTimeout_FailsStartupValidation(string timeout)
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoImapEmail(DiHelper.Section(("Server", "h"), ("UserName", "u"), ("Password", "p"), ("Timeout", timeout))));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("Timeout"));
    }

    [Fact]
    public void SubMillisecondTimeout_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoImapEmail(DiHelper.Section(("Server", "h"), ("UserName", "u"), ("Password", "p"), ("Timeout", "00:00:00.0005"))));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("Timeout"));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData(null, false)]
    public void AllowInvalidCertificates_BindsFromConfiguration_AndDefaultsToSecure(string? value, bool expected)
    {
        var entries = new List<(string, string?)> { ("Server", "h"), ("UserName", "u"), ("Password", "p") };
        if (value is not null) entries.Add(("AllowInvalidCertificates", value));
        using var provider = DiHelper.Provider(s => s.AddTabTabGoImapEmail(DiHelper.Section(entries.ToArray())));

        Assert.Equal(expected, provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ImapConfiguration>>().Value.AllowInvalidCertificates);
    }
}
