using TTG.Data.EF.Repository;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using TTG.Core.Data.Entities;
using System.Threading;
using System.Threading.Tasks;
using System;

namespace TTG.Modules.Messaging.Data.EF
{
    public class MessagingDbProvider : DbProvider
    {
        public MessagingDbProvider(MessagingDbContext dbContext) : base(dbContext)
        {
        }

    }
}
