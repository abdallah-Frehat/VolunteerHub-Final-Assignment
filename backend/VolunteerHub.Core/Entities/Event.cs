using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class Event
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? CoverImageUrl { get; set; }
        /// <summary>Invitation to the event's chat group. Only for its staff and approved volunteers.</summary>
        public string? GroupLink { get; set; }
        public string Status { get; set; } = "Draft"; 
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public int CoordinatorId { get; set; }
        public User? Coordinator { get; set; }

        public List<Shift> Shifts { get; set; } = [];
        public List<EventSkill> EventSkills { get; set; } = [];
    }
}
