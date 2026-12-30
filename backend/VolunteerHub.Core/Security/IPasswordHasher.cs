using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Security
{
    
    public interface IPasswordHasher
    {
        string Hash(string password);
        bool Verify(string password, string hash);
    }
}
