using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Security;

namespace VolunteerHub.Infra.Data
{
    public static class SeedStatuses
    {
        public const string Draft = "Draft";
        public const string Published = "Published";
        public const string Completed = "Completed";
        public const string Cancelled = "Cancelled";

        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
        public const string Attended = "Attended";
        public const string NoShow = "NoShow";
    }

    public static class DbSeeder
    {
        public static void Seed(AppDbContext db, IPasswordHasher hasher)
        {
            SeedSkills(db);
            SeedVolunteers(db, hasher);
            SeedVolunteerProfiles(db);
            SeedVolunteerSkills(db);
            SeedEvents(db);
            SeedShifts(db);
            SeedSignups(db);
            SeedNotifications(db);
            UpdateTotalHours(db);
        }

        private static void SeedSkills(AppDbContext db)
        {
            if (db.Skills.Any()) return;

            var names = new[]
            {
                "First Aid", "Driving", "Teaching", "Cooking",
                "Photography", "Translation", "Logistics", "Fundraising"
            };

            foreach (var name in names)
                db.Skills.Add(new Skill { Name = name });

            db.SaveChanges();
        }

        private static void SeedVolunteers(AppDbContext db, IPasswordHasher hasher)
        {
            var role = db.Roles.FirstOrDefault(r => r.Name == Roles.Volunteer);
            if (role == null) return;

            var volunteers = new[]
            {
                ("Lina Haddad",   "lina@volunteerhub.com",   "0790000001"),
                ("Omar Khaled",   "omar@volunteerhub.com",   "0790000002"),
                ("Sara Nasser",   "sara@volunteerhub.com",   "0790000003"),
                ("Yousef Ali",    "yousef@volunteerhub.com", "0790000004"),
                ("Hala Mansour",  "hala@volunteerhub.com",   "0790000005"),
                ("Zaid Barakat",  "zaid@volunteerhub.com",   "0790000006"),
                ("Rana Saleh",    "rana@volunteerhub.com",   "0790000007"),
                ("Tariq Jaber",   "tariq@volunteerhub.com",  "0790000008"),
                ("Dina Qasem",    "dina@volunteerhub.com",   "0790000009"),
            };

            var password = hasher.Hash("Volunteer@123");
            var created = DateTime.UtcNow.AddDays(-120);

            foreach (var (name, email, phone) in volunteers)
            {
                if (db.Users.Any(u => u.Email == email)) continue;

                db.Users.Add(new User
                {
                    FullName = name,
                    Email = email,
                    PhoneNumber = phone,
                    PasswordHash = password,
                    RoleId = role.Id,
                    CreatedAt = created,
                    // A demo address has no mailbox to read the code in.
                    EmailVerifiedAt = created
                });
            }

            db.SaveChanges();
        }

        private static void SeedVolunteerProfiles(AppDbContext db)
        {
            var role = db.Roles.FirstOrDefault(r => r.Name == Roles.Volunteer);
            if (role == null) return;

            var cities = new[] { "Amman", "Irbid", "Zarqa", "Aqaba", "Salt" };
            var bios = new[]
            {
                "Loves helping the community.",
                "Available on weekends.",
                "Student looking for experience.",
                "Experienced in organizing events.",
                "Happy to join any cause."
            };

            var volunteers = db.Users
                .Where(u => u.RoleId == role.Id)
                .OrderBy(u => u.Id)
                .ToList();

            var existing = db.VolunteerProfiles
                .Select(vp => vp.UserId)
                .ToHashSet();

            for (int i = 0; i < volunteers.Count; i++)
            {
                var user = volunteers[i];
                if (existing.Contains(user.Id)) continue;

                db.VolunteerProfiles.Add(new VolunteerProfile
                {
                    UserId = user.Id,
                    City = cities[i % cities.Length],
                    DateOfBirth = new DateTime(1990 + (i % 12), 1 + (i % 12), 10 + i,
                        0, 0, 0, DateTimeKind.Utc),
                    Bio = bios[i % bios.Length],
                    TotalHours = 0
                });
            }

            db.SaveChanges();
        }

        private static void SeedVolunteerSkills(AppDbContext db)
        {
            if (db.VolunteerSkills.Any()) return;

            var skillIds = db.Skills
                .OrderBy(s => s.Id)
                .Select(s => s.Id)
                .ToList();
            if (skillIds.Count == 0) return;

            var profileIds = db.VolunteerProfiles
                .OrderBy(vp => vp.Id)
                .Select(vp => vp.Id)
                .ToList();

            for (int i = 0; i < profileIds.Count; i++)
            {
                for (int k = 0; k < 3; k++)
                {
                    db.VolunteerSkills.Add(new VolunteerSkill
                    {
                        VolunteerProfileId = profileIds[i],
                        SkillId = skillIds[(i + k * 2) % skillIds.Count]
                    });
                }
            }

            db.SaveChanges();
        }

        private static void SeedEvents(AppDbContext db)
        {
            if (db.Events.Any()) return;

            var coordRole = db.Roles.FirstOrDefault(r => r.Name == Roles.Coordinator);
            if (coordRole == null) return;

            var coordinators = db.Users
                .Where(u => u.RoleId == coordRole.Id)
                .OrderBy(u => u.Id)
                .ToList();
            if (coordinators.Count == 0) return;

            var skills = db.Skills.ToDictionary(s => s.Name, s => s.Id);
            if (skills.Count == 0) return;

            var today = DateTime.UtcNow.Date;

            var defs = new (string Title, string Desc, string Location, string City,
                            int Start, int End, string Status, string[] Skills)[]
            {
                ("Ramadan Food Drive",
                 "Pack and distribute food boxes to families in need.",
                 "Al-Hussein Community Center", "Amman",
                 5, 6, SeedStatuses.Published,
                 new[] { "Logistics", "Cooking", "Driving" }),

                ("Hospital Cheer Visit",
                 "Visit patients and bring gifts and a smile.",
                 "Al-Bashir Hospital", "Amman",
                 14, 15, SeedStatuses.Published,
                 new[] { "First Aid", "Translation" }),

                ("Winter Clothes Collection",
                 "Collect, sort and pack winter clothes for donation.",
                 "Irbid Youth Center", "Irbid",
                 20, 21, SeedStatuses.Draft,
                 new[] { "Logistics", "Fundraising" }),

                ("Beach Clean-up Day",
                 "Clean the public beach and raise awareness about plastic waste.",
                 "South Beach", "Aqaba",
                 -50, -46, SeedStatuses.Completed,
                 new[] { "Logistics", "Photography" }),

                ("Kids Reading Workshop",
                 "Reading and learning activities for children.",
                 "Zarqa Public Library", "Zarqa",
                 -20, -16, SeedStatuses.Completed,
                 new[] { "Teaching", "Translation" }),

                ("Charity Marathon",
                 "A charity run to raise funds. Cancelled due to weather.",
                 "Salt Old Town", "Salt",
                 10, 11, SeedStatuses.Cancelled,
                 new[] { "First Aid", "Fundraising", "Photography" }),
            };

            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];

                var ev = new Event
                {
                    Title = d.Title,
                    Description = d.Desc,
                    Location = d.Location,
                    City = d.City,
                    StartDate = today.AddDays(d.Start).AddHours(8),
                    EndDate = today.AddDays(d.End).AddHours(18),
                    Status = d.Status,
                    CreatedAt = today.AddDays(d.Start - 30),
                    CoordinatorId = coordinators[i % coordinators.Count].Id
                };

                foreach (var skillName in d.Skills)
                {
                    if (skills.TryGetValue(skillName, out var skillId))
                        ev.EventSkills.Add(new EventSkill { SkillId = skillId });
                }

                db.Events.Add(ev);
            }

            db.SaveChanges();
        }

        private static void SeedShifts(AppDbContext db)
        {
            if (db.Shifts.Any()) return;

            var events = db.Events.ToList();
            if (events.Count == 0) return;

            var defs = new (string EventTitle, int Day, int Hour, int Hours, int Capacity, string Title)[]
            {
                ("Ramadan Food Drive", 0, 8,  4, 5, "Morning Packing"),
                ("Ramadan Food Drive", 0, 13, 4, 4, "Afternoon Distribution"),
                ("Ramadan Food Drive", 1, 9,  3, 3, "Delivery Team"),

                ("Hospital Cheer Visit", 0, 10, 3, 4, "Morning Ward Visits"),
                ("Hospital Cheer Visit", 0, 14, 3, 3, "Afternoon Ward Visits"),
                ("Hospital Cheer Visit", 1, 10, 4, 3, "Gift Handout"),

                ("Winter Clothes Collection", 0, 9, 4, 5, "Sorting Team"),
                ("Winter Clothes Collection", 1, 9, 4, 4, "Packing Team"),

                ("Beach Clean-up Day", 0, 8, 4, 5, "Morning Clean-up"),
                ("Beach Clean-up Day", 1, 9, 4, 4, "Awareness Stand"),
                ("Beach Clean-up Day", 4, 8, 3, 3, "Final Sweep"),

                ("Kids Reading Workshop", 0, 9,  3, 4, "Story Time"),
                ("Kids Reading Workshop", 2, 10, 3, 3, "Reading Games"),
                ("Kids Reading Workshop", 4, 9,  4, 4, "Closing Workshop"),

                ("Charity Marathon", 0, 8, 4, 3, "Race Support"),
            };

            foreach (var d in defs)
            {
                var ev = events.FirstOrDefault(e => e.Title == d.EventTitle);
                if (ev == null) continue;

                var start = DateTime.SpecifyKind(
                    ev.StartDate.Date.AddDays(d.Day).AddHours(d.Hour),
                    DateTimeKind.Utc);

                db.Shifts.Add(new Shift
                {
                    EventId = ev.Id,
                    Title = d.Title,
                    StartTime = start,
                    EndTime = start.AddHours(d.Hours),
                    Capacity = d.Capacity
                });
            }

            db.SaveChanges();
        }

        private static void SeedSignups(AppDbContext db)
        {
            if (db.ShiftSignups.Any()) return;

            var role = db.Roles.FirstOrDefault(r => r.Name == Roles.Volunteer);
            if (role == null) return;

            var volunteers = db.Users
                .Where(u => u.RoleId == role.Id)
                .OrderBy(u => u.Id)
                .ToList();
            if (volunteers.Count == 0) return;

            var shifts = db.Shifts.ToDictionary(s => s.Title);
            if (shifts.Count == 0) return;

            var now = DateTime.UtcNow;

            
            var defs = new (string Shift, int Vol, string Status, string? Reason)[]
            {
             
                ("Morning Clean-up", 0, SeedStatuses.Attended, null),
                ("Morning Clean-up", 1, SeedStatuses.Attended, null),
                ("Morning Clean-up", 2, SeedStatuses.Attended, null),
                ("Morning Clean-up", 3, SeedStatuses.NoShow,   null),
                ("Morning Clean-up", 4, SeedStatuses.Attended, null),

                ("Awareness Stand",  1, SeedStatuses.Attended, null),
                ("Awareness Stand",  5, SeedStatuses.Attended, null),
                ("Awareness Stand",  6, SeedStatuses.Attended, null),
                ("Awareness Stand",  7, SeedStatuses.NoShow,   null),

                ("Final Sweep",      0, SeedStatuses.Attended,  null),
                ("Final Sweep",      2, SeedStatuses.Attended,  null),
                ("Final Sweep",      8, SeedStatuses.Cancelled, null),

               
                ("Story Time",       0, SeedStatuses.Attended, null),
                ("Story Time",       3, SeedStatuses.Attended, null),
                ("Story Time",       6, SeedStatuses.Attended, null),
                ("Story Time",       9, SeedStatuses.NoShow,   null),

                ("Reading Games",    1, SeedStatuses.Attended, null),
                ("Reading Games",    3, SeedStatuses.Attended, null),
                ("Reading Games",    7, SeedStatuses.Attended, null),

                ("Closing Workshop", 0, SeedStatuses.Attended, null),
                ("Closing Workshop", 2, SeedStatuses.Attended, null),
                ("Closing Workshop", 4, SeedStatuses.NoShow,   null),
                ("Closing Workshop", 8, SeedStatuses.Attended, null),

                
                ("Morning Packing",        0, SeedStatuses.Approved,  null),
                ("Morning Packing",        1, SeedStatuses.Approved,  null),
                ("Morning Packing",        2, SeedStatuses.Pending,   null),
                ("Morning Packing",        3, SeedStatuses.Rejected,  "Not enough experience for this shift."),
                ("Morning Packing",        4, SeedStatuses.Cancelled, null),

                ("Afternoon Distribution", 5, SeedStatuses.Approved,  null),
                ("Afternoon Distribution", 6, SeedStatuses.Pending,   null),

                ("Delivery Team",          1, SeedStatuses.Approved,  null),
                ("Delivery Team",          7, SeedStatuses.Pending,   null),

                // ---- Hospital Cheer Visit (Published) ----
                ("Morning Ward Visits",    2, SeedStatuses.Approved,  null),
                ("Morning Ward Visits",    8, SeedStatuses.Approved,  null),
                ("Morning Ward Visits",    9, SeedStatuses.Pending,   null),

                ("Afternoon Ward Visits",  3, SeedStatuses.Approved,  null),
                ("Afternoon Ward Visits",  4, SeedStatuses.Pending,   null),

                ("Gift Handout",           5, SeedStatuses.Approved,  null),

                // ---- Charity Marathon (Cancelled event) ----
                ("Race Support",           2, SeedStatuses.Cancelled, null),
                ("Race Support",           6, SeedStatuses.Cancelled, null),
            };

            foreach (var d in defs)
            {
                if (d.Vol >= volunteers.Count) continue;
                if (!shifts.TryGetValue(d.Shift, out var shift)) continue;

                var signup = new ShiftSignup
                {
                    ShiftId = shift.Id,
                    UserId = volunteers[d.Vol].Id,
                    Status = d.Status,
                    DecisionReason = d.Reason
                };

                switch (d.Status)
                {
                    case SeedStatuses.Attended:
                        signup.SignedUpAt = shift.StartTime.AddDays(-7);
                        signup.DecisionAt = signup.SignedUpAt.AddDays(1);
                        signup.CheckInTime = shift.StartTime.AddMinutes(5 + d.Vol * 2);
                        signup.HoursCredited = (int)(shift.EndTime - shift.StartTime).TotalHours;
                        break;

                    case SeedStatuses.NoShow:
                        signup.SignedUpAt = shift.StartTime.AddDays(-7);
                        signup.DecisionAt = signup.SignedUpAt.AddDays(1);
                        break;

                    case SeedStatuses.Approved:
                        signup.SignedUpAt = now.AddDays(-4);
                        signup.DecisionAt = now.AddDays(-3);
                        break;

                    case SeedStatuses.Rejected:
                        signup.SignedUpAt = now.AddDays(-4);
                        signup.DecisionAt = now.AddDays(-3);
                        break;

                    case SeedStatuses.Pending:
                        signup.SignedUpAt = now.AddDays(-2);
                        break;

                    case SeedStatuses.Cancelled:
                        signup.SignedUpAt = now.AddDays(-5);
                        break;
                }

                db.ShiftSignups.Add(signup);
            }

            db.SaveChanges();
        }

        
        private static void SeedNotifications(AppDbContext db)
        {
            if (db.Notifications.Any()) return;

            var now = DateTime.UtcNow;

            var signups = db.ShiftSignups
                .Include(s => s.User)
                .Include(s => s.Shift)
                    .ThenInclude(sh => sh!.Event)
                .OrderBy(s => s.Id)
                .ToList();

            var list = new List<Notification>();
            int n = 0;

            foreach (var s in signups)
            {
                var shift = s.Shift;
                var ev = shift?.Event;
                if (shift == null || ev == null || s.User == null) continue;

                var link = $"/events/{ev.Id}";
                var when = shift.StartTime.ToString("yyyy-MM-dd HH:mm");

                switch (s.Status)
                {
                    case SeedStatuses.Pending:
                        list.Add(new Notification
                        {
                            UserId = ev.CoordinatorId,
                            Title = "New sign-up",
                            Message = $"{s.User.FullName} signed up for \"{shift.Title}\" in {ev.Title}.",
                            Link = link,
                            IsRead = n % 3 == 0,
                            CreatedAt = s.SignedUpAt.AddMinutes(1)
                        });
                        n++;
                        break;

                    case SeedStatuses.Approved:
                        list.Add(new Notification
                        {
                            UserId = s.UserId,
                            Title = "Sign-up approved",
                            Message = $"You are approved for \"{shift.Title}\" in {ev.Title} ({when} UTC).",
                            Link = link,
                            IsRead = n % 2 == 0,
                            CreatedAt = s.DecisionAt ?? now.AddDays(-3)
                        });
                        n++;

                        if (shift.Title == "Morning Packing")
                        {
                            list.Add(new Notification
                            {
                                UserId = s.UserId,
                                Title = "Shift reminder",
                                Message = $"Reminder: \"{shift.Title}\" starts on {when} UTC.",
                                Link = link,
                                IsRead = false,
                                CreatedAt = now.AddHours(-1)
                            });
                        }
                        break;

                    case SeedStatuses.Rejected:
                        list.Add(new Notification
                        {
                            UserId = s.UserId,
                            Title = "Sign-up rejected",
                            Message = $"Your sign-up for \"{shift.Title}\" was rejected. Reason: {s.DecisionReason}",
                            Link = link,
                            IsRead = false,
                            CreatedAt = s.DecisionAt ?? now.AddDays(-3)
                        });
                        break;

                    case SeedStatuses.Cancelled when ev.Status == SeedStatuses.Cancelled:
                        list.Add(new Notification
                        {
                            UserId = s.UserId,
                            Title = "Event cancelled",
                            Message = $"The event \"{ev.Title}\" was cancelled. Your sign-up is cancelled.",
                            Link = link,
                            IsRead = n % 2 == 1,
                            CreatedAt = now.AddDays(-1)
                        });
                        n++;
                        break;
                }
            }

            db.Notifications.AddRange(list);
            db.SaveChanges();
        }

        private static void UpdateTotalHours(AppDbContext db)
        {
            var totals = db.ShiftSignups
                .Where(s => s.Status == SeedStatuses.Attended)
                .GroupBy(s => s.UserId)
                .Select(g => new { UserId = g.Key, Hours = g.Sum(x => x.HoursCredited) })
                .ToDictionary(x => x.UserId, x => x.Hours);

            var profiles = db.VolunteerProfiles.ToList();

            foreach (var p in profiles)
            {
                var hours = totals.TryGetValue(p.UserId, out var h) ? h : 0;
                if (p.TotalHours != hours)
                    p.TotalHours = hours;
            }

            db.SaveChanges();
        }
    }
}