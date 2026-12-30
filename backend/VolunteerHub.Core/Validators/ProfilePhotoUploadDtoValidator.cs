using System.IO;
using FluentValidation;
using VolunteerHub.Core.DTOs.VolunteerProfiles;

namespace VolunteerHub.Core.Validators;

public sealed class ProfilePhotoUploadDtoValidator : AbstractValidator<ProfilePhotoUploadDto>
{
    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
    private const long MaxLength = 2 * 1024 * 1024;

    public ProfilePhotoUploadDtoValidator()
    {
        RuleFor(x => x.FileName)
            .NotEmpty().WithMessage("A photo file is required.")
            .Must(HasAllowedExtension).WithMessage("Invalid image format.");

        RuleFor(x => x.Length)
            .GreaterThan(0).WithMessage("The photo file is empty.")
            .LessThanOrEqualTo(MaxLength).WithMessage("File size must not exceed 2MB.");
    }

    private static bool HasAllowedExtension(string fileName) =>
        !string.IsNullOrWhiteSpace(fileName) &&
        AllowedExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());
}
