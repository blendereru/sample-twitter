import { defineStore } from 'pinia';
import { ref } from 'vue';
import {
  getNotifications,
  getUnreadNotificationCount,
  markAllNotificationsAsRead,
  markNotificationAsRead,
} from '@/api/notifications';
import { notificationConnection } from '@/realtime/notificationConnection';
import { useAuthStore } from '@/stores/auth';
import type {
  NotificationRemovedDto,
  NotificationResponse,
  NotificationsReadDto,
} from '@/types/api';

const PAGE_SIZE = 30;

export const useNotificationStore = defineStore('notifications', () => {
  const authStore = useAuthStore();

  const notifications = ref<NotificationResponse[]>([]);
  const unreadCount = ref(0);
  const loading = ref(false);
  const loadingMore = ref(false);
  const hasMore = ref(false);
  const loadedOnce = ref(false);
  const viewingNotificationsPage = ref(false);
  const latestToast = ref<NotificationResponse | null>(null);

  let listenersBound = false;
  let toastTimer: ReturnType<typeof setTimeout> | null = null;

  function dismissToast() {
    latestToast.value = null;
    if (toastTimer) {
      clearTimeout(toastTimer);
      toastTimer = null;
    }
  }

  function showToast(notification: NotificationResponse) {
    latestToast.value = notification;
    if (toastTimer) {
      clearTimeout(toastTimer);
    }
    toastTimer = setTimeout(() => {
      latestToast.value = null;
      toastTimer = null;
    }, 4500);
  }

  function handleNotificationReceived(notification: NotificationResponse) {
    const exists = notifications.value.some((n) => n.id === notification.id);
    if (!exists) {
      notifications.value = [notification, ...notifications.value];
      if (!notification.readAt) {
        unreadCount.value += 1;
      }
      if (!viewingNotificationsPage.value) {
        showToast(notification);
      }
    }
  }

  function handleNotificationRemoved(removed: NotificationRemovedDto) {
    const existingIndex = notifications.value.findIndex((n) => n.id === removed.notificationId);
    let wasUnreadLocal = removed.wasUnread;

    if (existingIndex !== -1) {
      const existing = notifications.value[existingIndex];
      if (existing) {
        wasUnreadLocal = !existing.readAt;
      }
      notifications.value = notifications.value.filter((n) => n.id !== removed.notificationId);
    }

    if (wasUnreadLocal && unreadCount.value > 0) {
      unreadCount.value -= 1;
    }

    if (latestToast.value?.id === removed.notificationId) {
      dismissToast();
    }
  }

  function handleNotificationsRead(read: NotificationsReadDto) {
    if (read.notificationId == null) {
      notifications.value = notifications.value.map((n) =>
        n.readAt ? n : { ...n, readAt: read.readAt }
      );
      unreadCount.value = 0;
      return;
    }

    const idx = notifications.value.findIndex((n) => n.id === read.notificationId);
    if (idx !== -1) {
      const existing = notifications.value[idx];
      if (existing && !existing.readAt) {
        notifications.value[idx] = { ...existing, readAt: read.readAt };
        if (unreadCount.value > 0) {
          unreadCount.value -= 1;
        }
      }
    } else if (unreadCount.value > 0) {
      void loadUnreadCount();
    }
  }

  async function catchUpAfterReconnect() {
    if (!authStore.isAuthenticated) return;
    try {
      await loadUnreadCount();
      if (!loadedOnce.value) return;

      const newest = notifications.value[0];
      if (!newest) {
        await loadNotifications();
        return;
      }

      const missed = await getNotifications({ after: newest.id, limit: PAGE_SIZE });
      if (missed.length > 0) {
        const existingIds = new Set(notifications.value.map((n) => n.id));
        const uniqueNew = missed.filter((n) => !existingIds.has(n.id)).reverse();
        if (uniqueNew.length > 0) {
          notifications.value = [...uniqueNew, ...notifications.value];
        }
      }
    } catch {
      // Ignore transient catch-up failures; next load/reconnect will resync.
    }
  }

  function bindRealtimeListeners() {
    if (listenersBound) return;
    listenersBound = true;

    notificationConnection.onNotificationReceived(handleNotificationReceived);
    notificationConnection.onNotificationRemoved(handleNotificationRemoved);
    notificationConnection.onNotificationsRead(handleNotificationsRead);
    notificationConnection.onReconnected(() => {
      void catchUpAfterReconnect();
    });
  }

  async function connect() {
    if (!authStore.isAuthenticated) return;
    bindRealtimeListeners();
    await notificationConnection.start();
    await loadUnreadCount();
  }

  async function disconnect() {
    await notificationConnection.stop();
    notifications.value = [];
    unreadCount.value = 0;
    hasMore.value = false;
    loadedOnce.value = false;
    viewingNotificationsPage.value = false;
    dismissToast();
  }

  async function loadUnreadCount() {
    if (!authStore.isAuthenticated) return;
    try {
      unreadCount.value = await getUnreadNotificationCount();
    } catch {
      // Keep current count on transient failure.
    }
  }

  async function loadNotifications() {
    if (!authStore.isAuthenticated) return;
    loading.value = true;
    try {
      const [items, count] = await Promise.all([
        getNotifications({ limit: PAGE_SIZE }),
        getUnreadNotificationCount(),
      ]);
      notifications.value = items;
      unreadCount.value = count;
      hasMore.value = items.length === PAGE_SIZE;
      loadedOnce.value = true;
    } finally {
      loading.value = false;
    }
  }

  async function loadOlderNotifications() {
    if (!authStore.isAuthenticated || loadingMore.value || !hasMore.value) return;
    const oldest = notifications.value[notifications.value.length - 1];
    if (!oldest) return;

    loadingMore.value = true;
    try {
      const older = await getNotifications({ before: oldest.id, limit: PAGE_SIZE });
      const existingIds = new Set(notifications.value.map((n) => n.id));
      const uniqueOlder = older.filter((n) => !existingIds.has(n.id));
      notifications.value = [...notifications.value, ...uniqueOlder];
      hasMore.value = older.length === PAGE_SIZE;
    } finally {
      loadingMore.value = false;
    }
  }

  async function markAllAsRead() {
    if (!authStore.isAuthenticated || unreadCount.value === 0) return;

    const nowIso = new Date().toISOString();
    const prevNotifications = notifications.value;
    const prevUnreadCount = unreadCount.value;

    notifications.value = notifications.value.map((n) =>
      n.readAt ? n : { ...n, readAt: nowIso }
    );
    unreadCount.value = 0;

    try {
      await markAllNotificationsAsRead();
    } catch (err) {
      notifications.value = prevNotifications;
      unreadCount.value = prevUnreadCount;
      throw err;
    }
  }

  async function markAsRead(id: number) {
    if (!authStore.isAuthenticated) return;
    const idx = notifications.value.findIndex((n) => n.id === id);
    const target = idx !== -1 ? notifications.value[idx] : undefined;
    if (target?.readAt) return;

    const nowIso = new Date().toISOString();
    if (idx !== -1 && target) {
      notifications.value[idx] = { ...target, readAt: nowIso };
      if (unreadCount.value > 0) {
        unreadCount.value -= 1;
      }
    }

    try {
      await markNotificationAsRead(id);
    } catch {
      await loadUnreadCount();
    }
  }

  function setViewingNotificationsPage(active: boolean) {
    viewingNotificationsPage.value = active;
    if (active) {
      dismissToast();
    }
  }

  return {
    notifications,
    unreadCount,
    loading,
    loadingMore,
    hasMore,
    latestToast,
    connect,
    disconnect,
    loadUnreadCount,
    loadNotifications,
    loadOlderNotifications,
    markAllAsRead,
    markAsRead,
    dismissToast,
    setViewingNotificationsPage,
  };
});