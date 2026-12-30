/** Notification DTOs from Notifications/NotificationDtos.cs. */
export interface NotificationResponseDto {
  id: number;
  title: string;
  message: string;
  link: string | null;
  isRead: boolean;
  createdAt: string;
}

export interface UnreadCountResponseDto {
  count: number;
}

export interface MarkAllReadResponseDto {
  updatedCount: number;
}
