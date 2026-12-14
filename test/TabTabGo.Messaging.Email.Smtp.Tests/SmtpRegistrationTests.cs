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
    public async Task AddTabTabGoSmtpEmail_Section_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(DiHelper.Section(Valid)));
        using var scope = provider.CreateScope();

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.IsType<SmtpEmailMessagingClient>(scope.ServiceProvider.GetRequiredService<IEmailMessagingClient>());
        Assert.IsType<SmtpClientFactory>(provider.GetRequiredService<ISmtpClientFactory>());
        Assert.Equal("smtp.example.test", provider.GetRequiredService<IOptions<EmailConfiguration>>().Value.Server);
    }

    [Fact]
    public async Task AddTabTabGoSmtpEmail_Action_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.ServerPort = 25; }));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.Equal(25, provider.GetRequiredService<IOptions<EmailConfiguration>>().Value.ServerPort);
    }

    [Fact]
    public async Task MissingServer_FailsStartupValidation_NamingTheOption()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(DiHelper.Section(("ServerPort", "587"))));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("Server"));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("70000")]
    public async Task InvalidPort_FailsStartupValidation(string port)
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(DiHelper.Section(("Server", "h"), ("ServerPort", port))));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("ServerPort"));
    }

    [Fact]
    public async Task SubMillisecondTimeout_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.Timeout = TimeSpan.FromMicroseconds(500); }));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("Timeout"));
    }

    [Fact]
    public async Task OneMillisecondTimeout_PassesStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.Timeout = TimeSpan.FromMilliseconds(1); }));

        Assert.DoesNotContain(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("Timeout"));
    }

    [Fact]
    public async Task NonPositiveTimeout_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmtpEmail(o => { o.Server = "h"; o.Timeout = TimeSpan.Zero; }));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("Timeout"));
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
