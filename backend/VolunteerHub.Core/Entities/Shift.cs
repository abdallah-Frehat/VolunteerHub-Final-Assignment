using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class Shift
    {
        public int Id { get; set; }
        public int EventId { get; set; }
        public Event? Event { get; set; }

        public string Title { get; set; } = string.Empty;
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public int Capacity { get; set; }

        public string? QrToken { get; set; }
        public DateTime? QrTokenExpiresAt { get; set; }
        public string? PreviousQrToken { get; set; }
        public DateTime? PreviousQrTokenExpiresAt { get; set; }
        public List<ShiftSignup> ShiftSignups { get; set; } = [];
    }
}
