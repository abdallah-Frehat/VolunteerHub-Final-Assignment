namespace VolunteerHub.Core.DTOs.VolunteerProfiles;

/// <summary>
/// File metadata validated before any bytes are written to disk.
/// The browser-supplied name is used only to read the safe extension; the
/// storage service generates the physical filename.
/// </summary>
public sealed record ProfilePhotoUploadDto(string FileName, long Length);

public sealed record ProfilePhotoResponseDto(string PhotoUrl);
