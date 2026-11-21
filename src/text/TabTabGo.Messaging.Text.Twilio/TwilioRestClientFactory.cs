using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Text.Twilio;

/// <summary>
/// Builds the Twilio REST client every Twilio client of the process uses. The Twilio SDK creates a new <see cref="System.Net.Http.HttpClient"/>
/// (and handler, and connection pool) for each <see cref="TwilioRestClient"/> it builds without one, which leaks sockets when the
/// client is created per DI scope. All REST clients built here share one <see cref="System.Net.Http.HttpClient"/> for the process
/// (pooled connections recycled every two minutes, so DNS changes are followed); only the cheap REST client and its Twilio wrapper, which
/// hold the credentials and the last request, are created per client instance.
/// </summary>
internal static class TwilioRestClientFactory
{
    private static readonly System.Net.Http.HttpClient SharedHttpClient =
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    /// <summary>The pooled <see cref="System.Net.Http.HttpClient"/> shared by every REST client built by <see cref="Create"/>.</summary>
    internal static System.Net.Http.HttpClient SharedClient => SharedHttpClient;

    /// <summary>
    /// Creates a REST client for the account of <paramref name="options"/>. Only the pooled <see cref="System.Net.Http.HttpClient"/> is shared:
    /// each REST client gets its own <see cref="SystemNetHttpClient"/> wrapper, because Twilio's <c>HttpClient</c> base keeps the last request
    /// and response (account credentials, the number, the body) and a process-wide wrapper would retain them for the life of the process and
    /// race between concurrent sends.
    /// </summary>
    internal static ITwilioRestClient Create(TwilioConfiguration options) =>
        new TwilioRestClient(options.AccountsId, options.AuthToken, httpClient: new SystemNetHttpClient(SharedHttpClient));
}
