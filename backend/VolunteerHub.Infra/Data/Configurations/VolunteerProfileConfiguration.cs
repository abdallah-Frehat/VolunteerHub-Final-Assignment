using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Infra.Data.Configuration
{

    public class VolunteerProfileConfiguration : IEntityTypeConfiguration<VolunteerProfile>
    {
        public void Configure(EntityTypeBuilder<VolunteerProfile> builder)
        {
            builder.HasKey(vp => vp.Id);

            builder.HasOne(vp => vp.User)
                .WithOne(u => u.VolunteerProfile)
                .HasForeignKey<VolunteerProfile>(vp => vp.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Property(vp => vp.Bio)
                .HasMaxLength(500);
        }
    }
}