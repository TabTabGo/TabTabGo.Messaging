using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace TabTabGo.Messaging.Email
{
    public class EmailConfiguration 
    {
        // Create a "Url" attribute.
        public string Server { get; set; }
        public string UserName { get; set; }
        public string Password { get; set; }
        public int ServerPort { get; set; }
        public string FromEmail { get; set; }
        public string FromEmailDisplay { get; set; }
        public bool EnableSSL { get; set; } = true;
        public bool Debug { get; set; } = false;

    }
}
