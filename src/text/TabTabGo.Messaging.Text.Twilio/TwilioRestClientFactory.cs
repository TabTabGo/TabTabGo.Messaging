using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Text.Twilio;

/// <summary>
/// Builds the Twilio REST client every Twilio client of the process uses. The Twilio SDK creates a new <see cref="System.Net.Http.HttpClient"/>
/// (and handler, and connection pool) for each <see cref="TwilioRestClient"/> it builds without one, which leaks sockets when the
/// client is created per DI scope. All REST clients built here share one <see cref="System.Net.Http.HttpClient"/> for the process
/// (pooled connections recycled every two minutes, so DNS changes are followed); only the cheap REST client, which holds the
/// credentials, is created per client instance.
/// </summary>
internal static class TwilioRestClientFactory
{
    private static readonly System.Net.Http.HttpClient SharedHttpClient =
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    private static readonly SystemNetHttpClient SharedTwilioHttpClient = new(SharedHttpClient);

    /// <summary>The Twilio HTTP transport shared by every REST client built by <see cref="Create"/>.</summary>
    internal static global::Twilio.Http.HttpClient SharedTransport => SharedTwilioHttpClient;

    /// <summary>Creates a REST client for the account of <paramref name="options"/> over the shared transport.</summary>
    internal static ITwilioRestClient Create(TwilioConfiguration options) =>
        new TwilioRestClient(options.AccountsId, options.AuthToken, httpClient: SharedTwilioHttpClient);
}
