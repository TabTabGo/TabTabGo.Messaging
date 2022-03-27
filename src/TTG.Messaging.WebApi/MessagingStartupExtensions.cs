using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using TTG.Core.Data.Repository;
using TTG.Messaging.Entities;
using TTG.Messaging.Services;
using TTG.Messaging.Services.Services;
using TTG.Modules.Messaging.Data.EF;

namespace TTG.Messaging.WebApi
{
    public static class MessagingStartupExtensions
    {
       

        public static IMvcBuilder RegisterMessagingControllers(this IMvcBuilder services)
        {
            var assemblyRef = Assembly.GetExecutingAssembly();
            services.AddApplicationPart(assemblyRef).AddControllersAsServices();
            return services;
        }
    }
}
