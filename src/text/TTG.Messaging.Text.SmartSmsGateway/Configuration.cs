using System;

namespace TTG.Messaging.Text.SmartSmsGateway
{
    public class Configuration : TextConfiguration
    {
        public string Username { get; set; }
        public string Password { get; set; }
        public string RequestUrl { get; set; }
    }
}
