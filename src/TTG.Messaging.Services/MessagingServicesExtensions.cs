using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;
using TTG.Core.Data.Repository;
using TTG.Messaging.Entities;
using TTG.Messaging.Models;
using TTG.Messaging.Services.Services;
using TTG.Modules.Messaging.Data.EF;
using TTG.Modules.References.Entities;
using TTG.Modules.References.Services;
using TTG.Modules.References.Services.Contract;

namespace TTG.Messaging.Services
{
   public static class MessagingServicesExtensions
    {
        public static IServiceCollection RegisterMessagingServices(this IServiceCollection services, bool registerDbProvider = true)
        {

            //services.AddTransient<IEventService<Event>, EventService<Event>>();
            //services.AddTransient<IStatusService<Status>, StatusService<Status>>();
            services.AddTransient<IGroupService, GroupService>();
            services.AddTransient<IMessageService<Message>, MessageService<Message>>();
            services.AddTransient<IMessageService<EmailMessage>, MessageService<EmailMessage>>();
            services.AddTransient<IMessageService<TextMessage>, MessageService<TextMessage>>();

            if (registerDbProvider)
            {
                services.AddScoped<IDbProvider, MessagingDbProvider>();
            }


            return services;
        }
    }
}
