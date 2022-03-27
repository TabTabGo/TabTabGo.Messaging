using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System;
using System.Collections.Generic;
using System.Text;
using TTG.Data.EF.ModelBuilder;

using TTG.Core.Extensions;
using TTG.Identity.Data.EF;
using Newtonsoft.Json.Linq;
using TTG.Messaging.Entities;
using TTG.Modules.References.Entities;
using TTG.Modules.References.Data.EF;
using TTG.Modules.Pedigrees.Entities;
using TTG.Modules.Pedigrees.Data.EF;
using System.Linq;
using TTG.Messaging.Enums;
using TTG.Messaging.Models;

namespace TTG.Modules.Messaging.Data.EF
{
    public static class MessagingModelBuilder
    {
        public static void OnModelCreating(ModelBuilder modelBuilder, string schema = "Messaging" /* TODO, List of Tables */ )
        {
            IdentityModelBuilder.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Person>(mb => PedigreeModelBuilder.OnModelCreating(mb));

            modelBuilder.Entity<Message>(mb => MessagingModelBuilder.OnModelCreating(mb));
            modelBuilder.Entity<Participant>(mb => MessagingModelBuilder.OnModelCreating(mb));
            modelBuilder.Entity<MessageFile>(mb => MessagingModelBuilder.OnModelCreating(mb));
            modelBuilder.Entity<Group>(mb => MessagingModelBuilder.OnModelCreating(mb));
            modelBuilder.Entity<GroupMember>(mb => MessagingModelBuilder.OnModelCreating(mb));

            modelBuilder.Entity<Event>(mb => MessagingModelBuilder.OnDataCreating(mb));
            modelBuilder.Entity<Status>(mb => MessagingModelBuilder.OnDataCreating(mb));
            
            modelBuilder.Entity<Event>(mb => ReferenceBuilder.OnEventModelCreating(mb));
            modelBuilder.Entity<Status>(mb => ReferenceBuilder.OnStatusModelCreating(mb));
            
            //modelBuilder.Entity<Identity.Entities.Instance>(mb => IdentityModelBuilder.OnInstanceModelCreating(mb));
           
        }
        public static void OnModelCreating(EntityTypeBuilder<Message> modelBuilder, string schema = "Messaging")
        {
            modelBuilder.ToTable("Messages", schema);
            //Map Properties
            modelBuilder.Property(m => m.MessageId).ValueGeneratedOnAdd();
            modelBuilder.Property(m => m.Title).HasMaxLength(2000);
            modelBuilder.Property(m => m.ReferenceNo).HasMaxLength(50);
            modelBuilder.Property(m => m.ReferenceType).HasMaxLength(100);
            modelBuilder.Property(m => m.Source).HasMaxLength(100);

            modelBuilder.Property(a => a.Type)
                 .HasConversion(v => (short)v , v => (MessageType)v);

            modelBuilder.Property(a => a.ContentType)
                .HasConversion(v => (byte)v, v => (ContentType)v);

            modelBuilder.Property(a => a.Priority)
                .HasConversion(v => (byte)v, v => (MessagePriority)v);

            modelBuilder.Property(a => a.Body).HasColumnType("NTEXT");
             
            //Entity Key
            modelBuilder.HasKey(c => c.MessageId);
            //Entity Builder
            EntityBuilder.OnModelCreating(modelBuilder, buildExtraProperties: true);
            //Refrenece Proeprties
            modelBuilder.HasOne(c => c.Instance).WithMany().HasForeignKey(c => c.InstanceId);
            modelBuilder.HasOne(c => c.Group).WithMany().HasForeignKey(c => c.GroupId);
            modelBuilder.HasOne(c => c.Status).WithMany().HasForeignKey(c => c.StatusId);
            modelBuilder.HasOne(c => c.ReplayTo).WithMany().HasForeignKey(l => l.ReplayToMessageId).OnDelete(DeleteBehavior.ClientSetNull);
            //modelBuilder.HasMany(c => c.Senders).WithOne(p => p.Message).HasPrincipalKey(m=> m.MessageId).HasForeignKey(c => c.MessageId);
            //modelBuilder.HasMany(c => c.Recipients).WithOne(p => p.Message).HasPrincipalKey(m => m.MessageId).HasForeignKey(c => c.MessageId);
            //Ignore
            modelBuilder.Ignore(m => m.Senders);
            modelBuilder.Ignore(m => m.Recipients);

            modelBuilder.HasDiscriminator<MessageType>("Type")
                .HasValue<Message>(MessageType.General)
                .HasValue<EmailMessage>(MessageType.Email)
                .HasValue<TextMessage>(MessageType.Text)
                .HasValue<NotificationMessage>(MessageType.Notification)
                .HasValue<ConversationMessage>(MessageType.Conversation)
                .HasValue<FeedBackMessage>(MessageType.FeedBack)
                .HasValue<EnquiryMessage>(MessageType.Enquiry)
                ;

        }

        public static void OnModelCreating(EntityTypeBuilder<Participant> modelBuilder, string schema = "Messaging")
        {
            modelBuilder.ToTable("Participants", schema);
            //Map Properties
            modelBuilder.Property(p => p.Type);
            modelBuilder.Property(p => p.ReferenceNo).HasMaxLength(100);
            //Entity Key
            modelBuilder.HasKey(c => new { c.MessageId, c.PersonId, c.Type });
            //Entity Builder
            EntityBuilder.OnModelCreating(modelBuilder, buildExtraProperties: true);

            //Index
            modelBuilder.HasIndex(p => p.MessageId).HasName("IX_Participant_Message");
            modelBuilder.HasIndex(p => p.PersonId).HasName("IX_Participant_Person");

            modelBuilder.HasOne(p => p.Message).WithMany(m => m.Participants).HasForeignKey(p => p.MessageId);
            modelBuilder.HasOne(p => p.Person).WithMany().HasForeignKey(p => p.PersonId);
            modelBuilder.HasOne(p => p.Status).WithMany().HasForeignKey(p => p.StatusId);

            modelBuilder.HasDiscriminator<ParticipantType>("Type")
                .HasValue<Participant>(ParticipantType.CarbonCopy)
                .HasValue<Participant>(ParticipantType.BlindCarbonCopy)
                .HasValue<Sender>(ParticipantType.Sender)
                .HasValue<Recipient>(ParticipantType.Recipient);
        }

        public static void OnModelCreating(EntityTypeBuilder<MessageFile> modelBuilder, string schema = "Messaging")
        {
            modelBuilder.ToTable("MessageFiles", schema);
            //Map Properties

            //Entity Key
            modelBuilder.HasKey(c => new { c.MessageId, c.FileId });
            //Proeprties
            modelBuilder.HasOne(p => p.Message).WithMany(m => m.Files).HasForeignKey(p => p.MessageId);
            //modelBuilder.HasOne(p => p.File).WithMany().HasForeignKey(p => p.FileId);
            //Entity Builder
            EntityBuilder.OnModelCreating(modelBuilder, buildExtraProperties: true);
            //Index

        }
        public static void OnModelCreating(EntityTypeBuilder<Group> modelBuilder, string schema = "Messaging")
        {
            modelBuilder.ToTable("Groups", schema);
            //Map Properties
            modelBuilder.Property(c => c.GroupId).ValueGeneratedOnAdd();
            modelBuilder.Property(c => c.Name).HasMaxLength(2000);
            modelBuilder.Property(c => c.Code).HasMaxLength(200);
            modelBuilder.Property(c => c.Description);
           
            //Entity Key
            modelBuilder.HasKey(c => c.GroupId);
            //Proeprties
            modelBuilder.HasOne(p => p.Instance).WithMany().HasForeignKey(p => p.InstanceId);
            modelBuilder.HasOne(p => p.Status).WithMany().HasForeignKey(p => p.StatusId);
            //Entity Builder
            EntityBuilder.OnModelCreating(modelBuilder);
            //Index
            modelBuilder.HasIndex(a => a.Code).HasName("IX_Groups_Code");
        }

        public static void OnModelCreating(EntityTypeBuilder<GroupMember> modelBuilder, string schema = "Messaging")
        {
            modelBuilder.ToTable("GroupMembers", schema);
            //Map Properties
           
            //Entity Key
            modelBuilder.HasKey(c => new { c.GroupId, c.PersonId });
            //Proeprties
            modelBuilder.HasOne(p => p.Group).WithMany(g => g.Members).HasForeignKey(p => p.GroupId);
            modelBuilder.HasOne(p => p.Person).WithMany().HasForeignKey(p => p.PersonId);
            //Entity Builder
            EntityBuilder.OnModelCreating(modelBuilder, buildExtraProperties: true);
            //Index
           
        }

        public static void OnDataCreating(EntityTypeBuilder<Event> modelBuilder)
        {
            var eventList = Enum.GetValues(typeof(MessageEvent)).Cast<MessageEvent>().Select(es => new Event
            {
                EventId = (int)es,
                ApplyTo = "Messaging",
                Code = es.ToString(),
                Name = es.ToString(),
                CreatedBy = "TTG",
                IsEnabled = true,
                UpdatedBy = "TTG",
                UpdatedDate = new DateTimeOffset(new DateTime(2018, 1, 1)),
                CreatedDate = new DateTimeOffset(new DateTime(2018, 1, 1))
            }).ToArray();

            modelBuilder.HasData(eventList);
        }

        public static void OnDataCreating(EntityTypeBuilder<Status> modelBuilder)
        {  
            var statusList = Enum.GetValues(typeof(MessageStatus)).Cast<MessageStatus>().Select( es => new Status {
                    StatusId = (int)es,
                    ApplyTo = "Messaging",
                    Code = es.ToString(),
                    Name = es.ToString(),
                    CreatedBy = "TTG",
                    IsEnabled = true,
                    UpdatedBy = "TTG",
                    UpdatedDate = new DateTimeOffset(new DateTime(2018, 1, 1)),
                    CreatedDate = new DateTimeOffset(new DateTime(2018, 1, 1))}).ToArray();
           
            modelBuilder.HasData(statusList);
        }

    }
}
