using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Security
{
    public interface ITokenService
    {
        public (string Token, DateTime ExpiresAt) CreateToken(User user); 
            }
}
