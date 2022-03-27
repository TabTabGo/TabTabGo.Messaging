using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Configuration;

namespace TTG.Messaging.Email.SendGrid
{
    public class EmailConfiguration : TTG.Messaging.Email.EmailConfiguration
    {

        public string ApiKey { get; set; }
        public string Version { get; set; }
        public string UrlPath { get; set; }
        public bool EnableClickTracking { get; set; }
        public bool EnableTextClickTracking { get; set; }
    }
}
