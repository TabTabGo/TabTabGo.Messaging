using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

using Microsoft.Extensions.Options;
using System.Net.Http;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification.Expo
{
    public class ExpoNotificationProvider : INotificationProvider
    {
        private readonly ExpoConfiguration _configuration;
        private readonly Func<HttpClient> _httpClientFactory;

        public string Provider => "Expo";

        public ExpoNotificationProvider(
            IOptions<ExpoConfiguration> configuration
        ) : this(configuration, () => new HttpClient())
        {
        }

        /// <summary>Test seam (InternalsVisibleTo): supplies the HTTP transport.</summary>
        internal ExpoNotificationProvider(IOptions<ExpoConfiguration> configuration, Func<HttpClient> httpClientFactory)
        {
            _configuration = configuration.Value;
            _httpClientFactory = httpClientFactory;
        }

        public async Task<IDictionary<MobileParticipant, MessageResult>> PushNotification(
            IEnumerable<MobileParticipant> users, NotificationMessage message,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var config = _configuration;

            var expoMessage = MapExpoMessage(message, config);
            // MSG-61: one ordered list drives both the messages sent and the pairing of results with users.
            var orderedUsers = users.OrderBy(ud => ud.DisplayName).ToList();
            var expoMessages = orderedUsers.Select(ud => GetExpoMessage(ud.Token, expoMessage)).ToList();
            int total = expoMessages.Count;
            int numberBatches = (int) Math.Ceiling((decimal) total / config.MaxMessageSendPerRequest);
            var results = new List<MessageResult>();
            for (int i = 0; i < numberBatches; i++)
            {
                var messages = expoMessages.Skip(i * config.MaxMessageSendPerRequest)
                    .Take(config.MaxMessageSendPerRequest).ToList();
                results.AddRange(await PushNotification(messages, config, cancellationToken));
            }
            //TODO handle the message error 
            // Should add to queue to get message status 

            //TODO find better way to join message sent and user
            // MSG-31: Participant.Equals ignores the device token, so two devices of one user are "equal";
            // the dictionary compares by reference (the signature is unchanged).
            var userMessageResult = new Dictionary<MobileParticipant, MessageResult>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < orderedUsers.Count; i++)
            {
                if (i < results.Count)
                {
                    userMessageResult[orderedUsers[i]] = results[i];
                }
            }

            return userMessageResult;
        }

        private async Task<IEnumerable<MessageResult>> PushNotification(IList<JObject> messages,
            ExpoConfiguration config, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = null;
            var results = new List<MessageResult>();
            using (var client = _httpClientFactory())
            {
                //client.Headers.Add("accept", "application/json");
                //client.Headers.Add("accept-encoding", "gzip, deflate");
                //client.Headers.Add("Content-Type", "application/json");
                var body = JArray.FromObject(messages);
                try
                {
                    response = await client.PostAsync(config.PushUrl,
                        new StringContent(body.ToString(), System.Text.Encoding.UTF8, "application/json"), cancellationToken);
                }
                catch (Exception ex)
                {
                    // MSG-61: a transport failure fails every message of the batch, so later results stay aligned.
                    results.AddRange(messages.Select(_ => new MessageResult {Exception = MessageException.Sanitize(ex), Succeeded = false}));
                }
            }

            if (response != null)
            try
            {
                //if(response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Created || response.StatusCode == HttpStatusCode.Accepted)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    var json = JObject.Parse(content);
                    if (json["errors"] != null)
                    {
                        foreach (var error in json["errors"])
                        {
                            results.Add(new MessageResult
                            {
                                Exception = new MessageException(message: error["message"].ToString(),
                                    code: SafeCode(error["code"]?.ToString())),
                                Succeeded = false
                            });
                        }
                    }

                    if (json["data"] != null)
                    {
                        foreach (var item in json["data"])
                        {
                            if (item["status"].ToString() == "ok")
                            {
                                results.Add(new MessageResult
                                    {IdentifierToken = item["id"].ToString(), Succeeded = true});
                            }
                            else
                            {
                                results.Add(new MessageResult
                                {
                                    Exception = new MessageException(message: item["message"].ToString(),
                                        code: SafeCode(item["details"]?["error"]?.ToString())),
                                    Succeeded = false
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or NullReferenceException or InvalidCastException or InvalidOperationException or System.Net.Http.HttpRequestException or System.IO.IOException)
            {
                // A gateway page (HTML), an unexpected shape (a "data" element that is not an object throws InvalidOperationException), or a connection that
                // broke while the body was read: this batch fails, the results of the batches already sent are kept.
                results.Clear();
                results.Add(new MessageResult { Succeeded = false, Exception = new MessageException("Expo response could not be read", ex, "EXPO_BAD_RESPONSE") });
            }

            // MSG-61: exactly one result per message, whatever Expo answered (a request-level {"errors":[...]} body
            // carries fewer entries than messages and would shift every later batch).
            if (results.Count != messages.Count)
            {
                var firstError = results.FirstOrDefault(r => r.Exception != null)?.Exception;
                var detail = results.Count == 0 ? "Expo returned no result" : $"Expo returned {results.Count} result(s) for {messages.Count} message(s)";
                return messages.Select(_ => new MessageResult { Succeeded = false, Exception = new MessageException(detail, firstError, "EXPO_BAD_RESPONSE") }).ToList();
            }

            return results;
        }

        // The provider's error code ends up in MessageException.Code (and in logs): only a short identifier-like value is kept, after
        // redaction; anything else (text, a number, a token) becomes a fixed code.
        private static string SafeCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            var redacted = new MessageException(code).Detail;
            return redacted.Length <= 64 && redacted.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.')
                ? redacted
                : "EXPO_ERROR";
        }

        private JObject GetExpoMessage(string token, JObject message)
        {
            dynamic expoMessage = message.DeepClone();
            expoMessage.to = token;
            return expoMessage;
        }

        /// <summary>
        ///   {
        ///     /**
        ///     * An Expo push token specifying the recipient of this message.
        ///     */
        ///    to: string,
        ///    
        ///    /**
        ///     * A JSON object delivered to your app. It may be up to about 4KiB; the total
        ///     * notification payload sent to Apple and Google must be at most 4KiB or else
        ///     * you will get a "Message Too Big" error.
        ///     */
        ///    data?: Object,
        ///    
        ///    /**
        ///     * The title to display in the notification. Devices often display this in
        ///     * bold above the notification body. Only the title might be displayed on
        ///     * devices with smaller screens like Apple Watch.
        ///     */
        ///    title?: string,
        ///    
        ///    /**
        ///     * The message to display in the notification
        ///     */
        ///    body?: string,
        ///    
        ///    /**
        ///     * Time to Live: the number of seconds for which the message may be kept
        ///     * around for redelivery if it hasn't been delivered yet. Defaults to
        ///     * `undefined` in order to use the respective defaults of each provider.
        ///     * These are 0 for iOS/APNs and 2419200 (4 weeks) for Android/FCM.
        ///     *
        ///     * On Android, we make a best effort to deliver messages with zero TTL
        ///     * immediately and do not throttle them.
        ///     *
        ///     * However, note that setting TTL to a low value (e.g. zero) can prevent
        ///     * normal-priority notifications from ever reaching Android devices that are
        ///     * in doze mode. In order to guarantee that a notification will be delivered,
        ///     * TTL must be long enough for the device to wake from doze mode.
        ///     *
        ///     * This field takes precedence over `expiration` when both are specified.
        ///     */
        ///    ttl?: number,
        ///    
        ///    /**
        ///     * A timestamp since the UNIX epoch specifying when the message expires. This
        ///     * has the same effect as the `ttl` field and is just an absolute timestamp
        ///     * instead of a relative time.
        ///     */
        ///    expiration?: number,
        ///    
        ///    /**
        ///     * The delivery priority of the message. Specify "default" or omit this field
        ///     * to use the default priority on each platform, which is "normal" on Android
        ///     * and "high" on iOS.
        ///     *
        ///     * On Android, normal-priority messages won't open network connections on
        ///     * sleeping devices and their delivery may be delayed to conserve the battery.
        ///     * High-priority messages are delivered immediately if possible and may wake
        ///     * sleeping devices to open network connections, consuming energy.
        ///     *
        ///     * On iOS, normal-priority messages are sent at a time that takes into account
        ///     * power considerations for the device, and may be grouped and delivered in
        ///     * bursts. They are throttled and may not be delivered by Apple. High-priority
        ///     * messages are sent immediately. Normal priority corresponds to APNs priority
        ///     * level 5 and high priority to 10.
        ///     */
        ///    priority?: 'default' | 'normal' | 'high',
        ///    
        ///    // iOS-specific fields
        ///    
        ///    /**
        ///     * The subtitle to display in the notification below the title
        ///     */
        ///    subtitle?: string,
        ///    
        ///    /**
        ///     * A sound to play when the recipient receives this notification. Specify
        ///     * "default" to play the device's default notification sound, or omit this
        ///     * field to play no sound.
        ///     *
        ///     * Note that on apps that target Android 8.0+ (if using `expo build`, built
        ///     * in June 2018 or later), this setting will have no effect on Android.
        ///     * Instead, use `channelId` and a channel with the desired setting.
        ///     */
        ///    sound?: 'default' | null,
        ///    
        ///    /**
        ///     * Number to display in the badge on the app icon. Specify zero to clear the
        ///     * badge.
        ///     */
        ///    badge?: number,
        ///    
        ///    /**
        ///     * ID of the Notification Category through which to display this notification.
        ///     * 
        ///     * To send a notification with category to the Expo client, prefix the string
        ///     * with the experience ID (`@user/experienceId:yourCategoryId`). For standalone/ejected
        ///     * applications, use plain `yourCategoryId`.
        ///     */
        ///    _category?: string
        ///    
        ///    // Android-specific fields
        ///    
        ///    /**
        ///     * ID of the Notification Channel through which to display this notification
        ///     * on Android devices. If an ID is specified but the corresponding channel
        ///     * does not exist on the device (i.e. has not yet been created by your app),
        ///     * the notification will not be displayed to the user.
        ///     *
        ///     * If left null, a "Default" channel will be used, and Expo will create the
        ///     * channel on the device if it does not yet exist. However, use caution, as
        ///     * the "Default" channel is user-facing and you may not be able to fully
        ///     * delete it.
        ///     */
        ///    channelId?: string
        ///   }
        /// </summary>
        /// <param name="message"></param>
        /// <param name="config"></param>
        /// <returns></returns>
        internal static JObject MapExpoMessage(NotificationMessage message, ExpoConfiguration config)
        {
            dynamic expoMsg = new JObject();

            expoMsg.title = message.Subject;
            expoMsg.priority = message.Priority.ToString().ToLower();
            expoMsg.body = message.Body;

            if (message.Properties != null && message.Properties.ContainsKey("category"))
            {
                expoMsg._category = message.Properties["category"].ToString();
                message.Properties.Remove("category");
            }

            if (message.Properties != null && message.Properties.ContainsKey("subtitle"))
            {
                expoMsg.subtitle = message.Properties["subtitle"].ToString();
                message.Properties.Remove("subtitle");
            }

            if (message.Properties != null && message.Properties.ContainsKey("sound"))
            {
                expoMsg.sound = message.Properties["sound"].ToString();
                message.Properties.Remove("sound");
            }

            if (message.Properties != null && message.Properties.ContainsKey("badge"))
            {
                expoMsg.badge = message.Properties["badge"].ToString();
                message.Properties.Remove("badge");
            }

            if (message.Properties != null && message.Properties.ContainsKey("channelId"))
            {
                expoMsg.channelId = message.Properties["channelId"].ToString();
                message.Properties.Remove("channelId");
            }

            if (message.Properties != null && message.Properties.ContainsKey("expiration"))
            {
                expoMsg.ttl = int.Parse(message.Properties["expiration"].ToString());
                message.Properties.Remove("expiration");
            }
            else
            {
                expoMsg.ttl = config.DefaultExpiration;
            }

            if (message.Properties != null && message.Properties.ContainsKey("ttl"))
            {
                expoMsg.ttl = int.Parse(message.Properties["ttl"].ToString());
                message.Properties.Remove("ttl");
            }
            else
            {
                expoMsg.ttl = config.DefaultTtl;
            }

            if (expoMsg.data == null)
            {
                expoMsg.data = new JObject();
            }

            if (message.Properties != null && message.Properties.Any())
            {
                expoMsg.data = JObject.FromObject(message.Properties); // MSG-60: a dictionary is not a JToken
            }

            if (message.Files != null && message.Files.Any())
            {
                expoMsg.data.files = JArray.FromObject(message.Files.Select(f => f.FileName).ToArray());
            }

            // Add title and message 
            expoMsg.data.message = JObject.FromObject(new {title = message.Subject, body = message.Body});

            return expoMsg;
        }
    }
}