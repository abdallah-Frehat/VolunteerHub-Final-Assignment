using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.DTOs.Shifts;

namespace VolunteerHub.Core.DTOs
{
    public class EventResponseDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? CoverImageUrl { get; set; }
        /// <summary>Sent only to the staff who manage the event; null for everybody else.</summary>
        public string? GroupLink { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public int CoordinatorId { get; set; }
        public string? CoordinatorName { get; set; }
        public List<EventSkillDto> RequiredSkills { get; set; } = [];
        public List<ShiftResponseDto> Shifts { get; set; } = [];
    }
}
