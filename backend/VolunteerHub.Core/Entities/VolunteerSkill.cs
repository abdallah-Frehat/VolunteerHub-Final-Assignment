using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class VolunteerSkill
    {
        public int VolunteerProfileId { get; set; }
        public VolunteerProfile? VolunteerProfile { get; set; }

        public int SkillId { get; set; }
        public Skill? Skill { get; set; }
    }
}
