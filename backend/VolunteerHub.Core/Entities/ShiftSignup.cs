using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class ShiftSignup
    {
        public int Id { get; set; }
        public int ShiftId { get; set; }
        public Shift? Shift { get; set; }

        public int UserId { get; set; }
        public User? User { get; set; }

        public string Status { get; set; } = "Pending";
        public DateTime SignedUpAt { get; set; } = DateTime.UtcNow;
        public DateTime? DecisionAt { get; set; }
        public string? DecisionReason { get; set; }
        public DateTime? CheckInTime { get; set; }
        public decimal HoursCredited { get; set; } = 0m;
    }
}