using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Infra.Data.Configurations
{
    public class ShiftSignupConfiguration : IEntityTypeConfiguration<ShiftSignup>
    {
        public void Configure(EntityTypeBuilder<ShiftSignup> builder)
        {
            builder.HasKey(ss => ss.Id);

            builder.HasIndex(ss => new { ss.ShiftId, ss.UserId })
                .IsUnique();

            builder.Property(ss => ss.Status)
                .IsRequired()
                .HasMaxLength(50);

            builder.HasOne(ss => ss.Shift)
                .WithMany(s => s.ShiftSignups)
                .HasForeignKey(ss => ss.ShiftId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(ss => ss.User)
                .WithMany(u => u.ShiftSignups)
                .HasForeignKey(ss => ss.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
