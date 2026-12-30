using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Repositry;

public interface IRoleRepository
{
    Task<Role?> GetByNameAsync(string name);
}
