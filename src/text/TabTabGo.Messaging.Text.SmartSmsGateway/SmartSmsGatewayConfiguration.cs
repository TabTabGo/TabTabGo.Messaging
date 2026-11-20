using System;

namespace TabTabGo.Messaging.Text.SmartSmsGateway
{
    public class SmartSmsGatewayConfiguration : TextConfiguration
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
        public string? RequestUrl { get; set; }
    }
}
