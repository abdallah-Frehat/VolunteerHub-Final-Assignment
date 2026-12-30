using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Entities
{
    public class Skill
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        public List<VolunteerSkill> VolunteerSkills { get; set; } = [];
        public List<EventSkill> EventSkills { get; set; } = [];
    }
}
