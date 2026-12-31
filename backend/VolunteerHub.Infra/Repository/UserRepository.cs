using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository
{
    public class UserRepository(AppDbContext db) : IUserRepositry
    {
        public async Task<User?> GetByEmailAsync(string email)
        {
            var normalized = email.Trim().ToLower();
            return await db.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email.ToLower() == normalized);
        }
        public async Task<bool> TryUseVerificationAttemptAsync(int userId, int limit) =>
            await db.Users
                .Where(u => u.Id == userId && u.EmailVerificationAttempts < limit)
                .ExecuteUpdateAsync(set => set.SetProperty(
                    u => u.EmailVerificationAttempts,
                    u => u.EmailVerificationAttempts + 1)) == 1;

        public async Task AddAsync(User user)
        {
            await db.Users.AddAsync(user);
            await db.SaveChangesAsync();
        }

        public async Task<User?> GetByIdAsync(int id)
        {
            return await db.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Id == id);
        }

        public async Task UpdateAsync(User user)
        {
            db.Users.Update(user);
            await db.SaveChangesAsync();
        }
        public async Task<(List<User> Users, int TotalCount)> GetPagedUsersAsync(
    string? search,
    string? roleName,
    bool? isActive,
    int page,
    int pageSize)
        {
            var query = db.Users
                .AsNoTracking()
                .Include(u => u.Role)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(u =>
                    EF.Functions.ILike(u.FullName, pattern) ||
                    EF.Functions.ILike(u.Email, pattern));
            }

            if (!string.IsNullOrWhiteSpace(roleName))
            {
                var normalizedRole = roleName.Trim();
                query = query.Where(u => u.Role != null && EF.Functions.ILike(u.Role.Name, normalizedRole));
            }

            if (isActive.HasValue)
            {
                query = query.Where(u => u.IsActive == isActive.Value);
            }

            var totalCount = await query.CountAsync();

            var users = await query
                .OrderByDescending(u => u.CreatedAt)
                .ThenBy(u => u.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (users, totalCount);
        }
    }
}
