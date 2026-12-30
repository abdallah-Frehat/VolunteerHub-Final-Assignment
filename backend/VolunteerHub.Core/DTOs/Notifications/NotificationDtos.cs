namespace VolunteerHub.Core.DTOs.Notifications;

public sealed record NotificationResponseDto(
    int Id,
    string Title,
    string Message,
    string? Link,
    bool IsRead,
    DateTime CreatedAt);

public sealed record UnreadCountResponseDto(int Count);

public sealed record MarkAllReadResponseDto(int UpdatedCount);
