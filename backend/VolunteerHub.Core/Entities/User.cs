using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class User
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string? PhotoUrl { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Null until the owner entered the code sent to the address; signing in needs it.</summary>
        public DateTime? EmailVerifiedAt { get; set; }
        /// <summary>Hashed like a password; the code itself is only in the email.</summary>
        public string? EmailVerificationCodeHash { get; set; }
        public int EmailVerificationAttempts { get; set; }
        public DateTime? EmailVerificationExpiresAt { get; set; }
        public DateTime? EmailVerificationSentAt { get; set; }

        public int RoleId { get; set; }
        public Role? Role { get; set; }

        public VolunteerProfile? VolunteerProfile { get; set; }
        public List<Event> OrganizedEvents { get; set; } = [];
        public List<ShiftSignup> ShiftSignups { get; set; } = [];
        public List<Notification> Notifications { get; set; } = [];
        public string? PasswordResetTokenHash { get; set; }

        public DateTime? PasswordResetExpiresAt { get; set; }
    }

    public static class Roles
    {
        public const string Admin = "Admin";
        public const string Coordinator = "Coordinator";
        public const string Volunteer = "Volunteer";
    }
}
