using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.EntityFrameworkCore;


namespace TTG.Modules.Messaging.Data.EF
{
    public class MessagingDbContext : DbContext
    {
        public MessagingDbContext(DbContextOptions options) : base(options)
        {
        }

        
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            MessagingModelBuilder.OnModelCreating(modelBuilder);

        }
    }
}
