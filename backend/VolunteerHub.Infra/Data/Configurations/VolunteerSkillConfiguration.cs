using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Infra.Data.Configurations
{
    public class VolunteerSkillConfiguration : IEntityTypeConfiguration<VolunteerSkill>
    {
        public void Configure(EntityTypeBuilder<VolunteerSkill> builder)
        {
            builder.HasKey(vs => new { vs.VolunteerProfileId, vs.SkillId });

            builder.HasOne(vs => vs.VolunteerProfile)
                .WithMany(vp => vp.VolunteerSkills)
                .HasForeignKey(vs => vs.VolunteerProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(vs => vs.Skill)
                .WithMany(s => s.VolunteerSkills)
                .HasForeignKey(vs => vs.SkillId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
