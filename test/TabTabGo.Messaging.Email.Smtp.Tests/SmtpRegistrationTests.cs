using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.Smtp.Tests;

/// <summary>FR-17: <c>AddTabTabGoSmtpEmail</c> registers the client and validates its options at start-up.</summary>
public class SmtpRegistrationTests : OfflineTest
{
    private static readonly (string, string?)[] Valid = { ("Server", "smtp.example.test"), ("ServerPort", "587"), ("FromEmail", "from@example.test") };

    [Fact]
    public void AddTabTabGoSmtpEmail_Section_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(DiHelper.Section(Valid)));
        using var scope = provider.CreateScope();

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.IsType<SmtpEmailMessagingClient>(scope.ServiceProvider.GetRequiredService<IEmailMessagingClient>());
        Assert.IsType<SmtpClientFactory>(provider.GetRequiredService<ISmtpClientFactory>());
        Assert.Equal("smtp.example.test", provider.GetRequiredService<IOptions<EmailConfiguration>>().Value.Server);
    }

    [Fact]
    public void AddTabTabGoSmtpEmail_Action_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.ServerPort = 25; }));

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.Equal(25, provider.GetRequiredService<IOptions<EmailConfiguration>>().Value.ServerPort);
    }

    [Fact]
    public void MissingServer_FailsStartupValidation_NamingTheOption()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(DiHelper.Section(("ServerPort", "587"))));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("Server"));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("70000")]
    public void InvalidPort_FailsStartupValidation(string port)
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(DiHelper.Section(("Server", "h"), ("ServerPort", port))));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("ServerPort"));
    }

    [Fact]
    public void SubMillisecondTimeout_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.Timeout = TimeSpan.FromMicroseconds(500); }));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("Timeout"));
    }

    [Fact]
    public void OneMillisecondTimeout_PassesStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.Timeout = TimeSpan.FromMilliseconds(1); }));

        Assert.DoesNotContain(DiHelper.StartupFailures(provider), f => f.Contains("Timeout"));
    }

    [Fact]
    public void NonPositiveTimeout_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.Timeout = TimeSpan.Zero; }));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("Timeout"));
    }

    [Fact]
    public void ACustomFactory_RegisteredFirst_IsKept()
    {
        var custom = new SmtpClientFactory();
        using var provider = DiHelper.Provider(s =>
        {
            s.AddSingleton<ISmtpClientFactory>(custom);
            s.AddTabTabGoSmtpEmail(o => o.Server = "h");
        });

        Assert.Same(custom, provider.GetRequiredService<ISmtpClientFactory>());
    }
}
