
namespace TabTabGo.Messaging.Text.Twilio;


    /// <summary>Twilio options.</summary>
    public class TwilioConfiguration : TextConfiguration
    {
      
        /// <summary>The Twilio account Sid.</summary>
        public string? AccountsId { get; set; }
        
        /// <summary>The Twilio auth token (from your secret store).</summary>
        public string? AuthToken { get; set; }

        /// <summary>
        /// The sender of the WhatsApp client (a number enabled for WhatsApp, without the <c>whatsapp:</c> prefix). Optional: the
        /// WhatsApp client falls back to <see cref="TextConfiguration.SenderId"/>.
        /// </summary>
        public string? WhatsAppSenderId { get; set; }

        /// <summary>A messaging service Sid; when set it is used instead of the sender number.</summary>
        public string? MessagingServiceSid { get; set; }


    }

