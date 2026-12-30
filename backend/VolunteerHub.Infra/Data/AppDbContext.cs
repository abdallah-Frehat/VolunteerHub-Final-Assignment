using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Data
{

    public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
    {
        public DbSet<User> Users => Set<User>();
        public DbSet<Role> Roles => Set<Role>();
        public DbSet<VolunteerProfile> VolunteerProfiles => Set<VolunteerProfile>();
        public DbSet<Skill> Skills => Set<Skill>();
        public DbSet<VolunteerSkill> VolunteerSkills => Set<VolunteerSkill>();
        public DbSet<Event> Events => Set<Event>();
        public DbSet<Shift> Shifts => Set<Shift>();
        public DbSet<ShiftSignup> ShiftSignups => Set<ShiftSignup>();
        public DbSet<Notification> Notifications => Set<Notification>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        }
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSeeding((context, _) =>
            {
                var requiredRoles = new[] { "Admin", "Volunteer", "Coordinator" };
                foreach (var roleName in requiredRoles)
                {
                    if (!context.Set<Role>().Any(r => r.Name == roleName))
                    {
                        context.Set<Role>().Add(new Role { Name = roleName });
                    }
                }
                context.SaveChanges();

                var adminRole = context.Set<Role>()
                    .FirstOrDefault(r => r.Name == "Admin");

                var volunteerRole = context.Set<Role>()
                    .FirstOrDefault(r => r.Name == "Volunteer");

                var coordinatorRole = context.Set<Role>()
                    .FirstOrDefault(r => r.Name == "Coordinator");

                if (adminRole != null && !context.Set<User>().Any(u => u.Email == "admin@volunteerhub.com"))
                {
                    context.Set<User>().Add(new User
                    {
                        FullName = "System Admin",
                        Email = "admin@volunteerhub.com",
                        PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
                        EmailVerifiedAt = DateTime.UtcNow,
                        RoleId = adminRole.Id
                    });
                }

                var volunteer = context.Set<User>()
                    .FirstOrDefault(u => u.Email == "Faris@volunteerhub.com");

                if (volunteer == null && volunteerRole != null)
                {
                    volunteer = new User
                    {
                        FullName = "Faris",
                        Email = "Faris@volunteerhub.com",
                        PasswordHash = BCrypt.Net.BCrypt.HashPassword("Faris@123"),
                        EmailVerifiedAt = DateTime.UtcNow,
                        RoleId = volunteerRole.Id
                    };

                    context.Set<User>().Add(volunteer);
                    context.SaveChanges();
                }

                if (volunteer != null && !context.Set<VolunteerProfile>()
                    .Any(vp => vp.UserId == volunteer.Id))
                {
                    context.Set<VolunteerProfile>().Add(new VolunteerProfile
                    {
                        UserId = volunteer.Id,
                        City = "Amman",
                        Bio = "Test Volunteer Profile",
                        TotalHours = 0
                    });
                }

                if (coordinatorRole != null && !context.Set<User>().Any(u => u.Email == "Mohannad@volunteerhub.com"))
                {
                    context.Set<User>().Add(new User
                    {
                        FullName = "Mohannad",
                        Email = "Mohannad@volunteerhub.com",
                        PasswordHash = BCrypt.Net.BCrypt.HashPassword("Mohannad@123"),
                        EmailVerifiedAt = DateTime.UtcNow,
                        RoleId = coordinatorRole.Id
                    });
                }

                context.SaveChanges();
            });
        }
    }
}