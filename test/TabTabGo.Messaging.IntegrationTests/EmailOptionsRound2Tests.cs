using MailKit.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>Round-2: SMTP and IMAP registered together keep separate options; port and socket defaults (C4, C7).</summary>
public class EmailOptionsRound2Tests
{
    [Fact]
    public async Task SmtpAndImap_WithDifferentServers_DoNotMerge_AndEachValidatesItsOwn()
    {
        using var provider = DiHelper.Provider(s =>
        {
            s.AddTabTabGoSmtpEmail(DiHelper.Section(("Server", "smtp.example.test"), ("ServerPort", "587")));
            s.AddTabTabGoImapEmail(DiHelper.Section(("Server", "imap.example.test"), ("ServerPort", "993"), ("UserName", "robot"), ("Password", "pw")));
        });

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        var smtp = provider.GetRequiredService<IOptions<SmtpConfiguration>>().Value;
        var imap = provider.GetRequiredService<IOptions<ImapConfiguration>>().Value;
        Assert.Equal("smtp.example.test", smtp.Server);
        Assert.Equal(587, smtp.ServerPort);
        Assert.Equal("imap.example.test", imap.Server);
        Assert.Equal(993, imap.ServerPort);
        Assert.Null(smtp.UserName);
        using var scope = provider.CreateScope();
        Assert.Equal("smtp.example.test", scope.ServiceProvider.GetRequiredService<SmtpEmailMessagingClient>().Host);
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ImapEmailMessagingClient>());
    }

    [Fact]
    public async Task ImapNeedsCredentials_SmtpDoesNot_WhenBothAreRegistered()
    {
        using var provider = DiHelper.Provider(s =>
        {
            s.AddTabTabGoSmtpEmail(DiHelper.Section(("Server", "smtp.example.test")));
            s.AddTabTabGoImapEmail(DiHelper.Section(("Server", "imap.example.test")));
        });

        var failures = await DiHelper.StartupFailuresAsync(provider);

        Assert.Contains(failures, f => f.Contains("UserName"));
        Assert.DoesNotContain(failures, f => f.Contains("Timeout"));
    }

    [Fact]
    public void LegacyEmailConfiguration_MirrorsTheFirstRegisteredProvider()
    {
        using var provider = DiHelper.Provider(s =>
        {
            s.AddTabTabGoSmtpEmail(DiHelper.Section(("Server", "smtp.example.test")));
            s.AddTabTabGoImapEmail(DiHelper.Section(("Server", "imap.example.test"), ("UserName", "u"), ("Password", "p")));
        });

        Assert.Equal("smtp.example.test", provider.GetRequiredService<IOptions<EmailConfiguration>>().Value.Server);
    }

    [Theory]
    [InlineData(EmailSecurity.SslOnConnect, true, 465)]
    [InlineData(EmailSecurity.SslOnConnect, false, 465)]
    [InlineData(EmailSecurity.StartTls, true, 587)]
    [InlineData(EmailSecurity.StartTls, false, 587)]
    [InlineData(EmailSecurity.None, true, 25)]
    [InlineData(EmailSecurity.Auto, true, 587)]
    [InlineData(EmailSecurity.Auto, false, 25)]
    public void Smtp_DefaultPort_FollowsTheSecurity(EmailSecurity security, bool ssl, int expected) =>
        Assert.Equal(expected, SmtpEmailMessagingClient.DefaultPort(ssl, security));

    [Theory]
    [InlineData(EmailSecurity.None, true, SecureSocketOptions.None)]
    [InlineData(EmailSecurity.StartTls, true, SecureSocketOptions.StartTls)]
    [InlineData(EmailSecurity.StartTls, false, SecureSocketOptions.StartTls)]
    [InlineData(EmailSecurity.SslOnConnect, false, SecureSocketOptions.SslOnConnect)]
    [InlineData(EmailSecurity.Auto, true, SecureSocketOptions.SslOnConnect)]
    [InlineData(EmailSecurity.Auto, false, SecureSocketOptions.StartTlsWhenAvailable)]
    public void Imap_SocketOptions_HonourSecurity(EmailSecurity security, bool ssl, SecureSocketOptions expected) =>
        Assert.Equal(expected, ImapEmailMessagingClient.SocketOptions(new EmailConfiguration { Security = security, EnableSSL = ssl }));
}
