using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Infra.Data.Configurations
{
    public class EventSkillConfiguration : IEntityTypeConfiguration<EventSkill>
    {
        public void Configure(EntityTypeBuilder<EventSkill> builder)
        {
            builder.HasKey(es => new { es.EventId, es.SkillId });

            builder.HasOne(es => es.Event)
                .WithMany(e => e.EventSkills)
                .HasForeignKey(es => es.EventId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(es => es.Skill)
                .WithMany(s => s.EventSkills)
                .HasForeignKey(es => es.SkillId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
