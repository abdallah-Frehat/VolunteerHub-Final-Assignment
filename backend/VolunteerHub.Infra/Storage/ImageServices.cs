using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Storage;

namespace VolunteerHub.Infra.Storage
{
    public class ImageServices : IImageServices
    {
        private readonly string _folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
        private static readonly string[] Allowed = { ".jpg", ".jpeg", ".png", ".gif", ".webp" };

        public async Task<string> SaveImageAsync(Stream content, string fileName, long length)
        {
            if (length == 0 || length > 2 * 1024 * 1024)
                throw new ArgumentException("File size must be between 0 and 2MB");

            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            if (!Allowed.Contains(ext))
                throw new Exception("Invalid image format");

            Directory.CreateDirectory(_folder);
            var name = $"{Guid.NewGuid()}{ext}";
            var path = Path.Combine(_folder, name);

            try
            {
                await using var file = File.Create(path);
                await content.CopyToAsync(file);
            }
            catch
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                throw;
            }

            return "/images/" + name;
        }

        void IImageServices.DeleteImage(string imageUrl)
        {
            if (string.IsNullOrEmpty(imageUrl))
                return;

            var path = Path.Combine(_folder, Path.GetFileName(imageUrl));
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}

