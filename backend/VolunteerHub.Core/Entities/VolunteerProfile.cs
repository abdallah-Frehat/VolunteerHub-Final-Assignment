using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class VolunteerProfile
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }

        public string? City { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string? Bio { get; set; }
        public decimal TotalHours { get; set; } = 0m;

        public List<VolunteerSkill> VolunteerSkills { get; set; } = [];
    }
}