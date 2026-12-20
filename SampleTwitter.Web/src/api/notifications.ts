import { apiClient } from '@/api/client';
import type {
  NotificationResponse,
  NotificationUnreadCountResponse,
} from '@/types/api';

export async function getNotifications(params?: {
  before?: number;
  after?: number;
  limit?: number;
}): Promise<NotificationResponse[]> {
  const { data } = await apiClient.get<NotificationResponse[]>('/notifications', { params });
  return data;
}

export async function getUnreadNotificationCount(): Promise<number> {
  const { data } = await apiClient.get<NotificationUnreadCountResponse>('/notifications/unread-count');
  return data.unreadCount;
}

export async function markAllNotificationsAsRead(): Promise<void> {
  await apiClient.post('/notifications/read');
}

export async function markNotificationAsRead(id: number): Promise<void> {
  await apiClient.post(`/notifications/${id}/read`);
}