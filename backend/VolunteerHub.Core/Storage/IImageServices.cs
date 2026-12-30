using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Storage
{
    public interface IImageServices
    {
        Task<string> SaveImageAsync(Stream content,string fileName,long length);
        void DeleteImage(string imageUrl);
    }
}
