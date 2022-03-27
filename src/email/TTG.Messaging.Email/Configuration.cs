using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


namespace TTG.Messaging.Email
{
    public class EmailConfigurationProvider
    {
        public static EmailConfiguration GetEmailConfiguration()
        {
            return GetEmailConfiguration("Emailonfiguration");
        }

        public static EmailConfiguration GetEmailConfiguration(string sectionName)
        {
            var config = new EmailConfiguration();
            return GetEmailConfiguration(sectionName, ref config);
        }

        public static EmailConfiguration GetEmailConfiguration(IConfiguration configuration)
        {
            return GetEmailConfiguration("Emailonfiguration", configuration);
        }
        public static EmailConfiguration GetEmailConfiguration(string sectionName, IConfiguration configuration)
        {
            return configuration.GetSection(sectionName) as EmailConfiguration;
        }
        public static EmailConfiguration GetEmailConfiguration(string sectionName, ref EmailConfiguration config)
        {
            var configBuilder = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json")
                .Build();

            configBuilder.GetSection(sectionName).Bind(config);
            return config;
        }
    }
}
