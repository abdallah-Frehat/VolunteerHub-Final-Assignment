using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;
namespace VolunteerHub.Infra.Repository
{
    public class RoleRepository (AppDbContext db) : IRoleRepository
    {
      
            public async Task<Role?> GetByNameAsync(string name)
            {
                return await db.Roles
                    .FirstOrDefaultAsync(r => r.Name == name);
            }
        }
}
