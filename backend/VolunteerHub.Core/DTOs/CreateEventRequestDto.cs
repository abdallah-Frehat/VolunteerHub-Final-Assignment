using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs
{
    public class CreateEventRequestDto
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? CoverImageUrl { get; set; }
        public string? GroupLink { get; set; }
        public List<int> RequiredSkillIds { get; set; } = [];
    }
}
