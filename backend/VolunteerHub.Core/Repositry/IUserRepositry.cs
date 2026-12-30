using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Repositry
{
    public interface IUserRepositry
    {
        Task<User?> GetByEmailAsync(string email);
        /// <summary>Counts one guess in the database, so parallel requests cannot exceed the limit.</summary>
        Task<bool> TryUseVerificationAttemptAsync(int userId, int limit);
        Task AddAsync(User user);
        Task<User?> GetByIdAsync(int id);
        Task UpdateAsync(User user);
        Task<(List<User> Users, int TotalCount)> GetPagedUsersAsync(string? search, string? roleName,
    bool? isActive, int page,int pageSize);
    }
}
