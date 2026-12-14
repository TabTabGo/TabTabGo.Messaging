using System;

namespace TabTabGo.Messaging.Text.SmartSmsGateway
{
    /// <summary>SmartSmsGateway options.</summary>
    public class SmartSmsGatewayConfiguration : TextConfiguration
    {
        /// <summary>The gateway user name.</summary>
        public string? Username { get; set; }
        /// <summary>The gateway password (from your secret store).</summary>
        public string? Password { get; set; }
        /// <summary>The absolute https URL requests are posted to (an http URL fails start-up validation).</summary>
        public string? RequestUrl { get; set; }
    }
}
