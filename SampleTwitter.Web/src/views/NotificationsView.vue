<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import {
  Bell,
  CheckCheck,
  Image as ImageIcon,
  Loader2,
  MessageCircle,
  Quote,
  RefreshCw,
  Repeat2,
} from 'lucide-vue-next';
import { useAuthStore } from '@/stores/auth';
import { useNotificationStore } from '@/stores/notifications';
import { parseApiError } from '@/api/client';
import type { NotificationResponse, NotificationType } from '@/types/api';

type FilterTab = 'All' | NotificationType;

const router = useRouter();
const authStore = useAuthStore();
const notificationStore = useNotificationStore();

const activeTab = ref<FilterTab>('All');
const error = ref<string | null>(null);
const markingAll = ref(false);

const tabs: { key: FilterTab; label: string }[] = [
  { key: 'All', label: 'All' },
  { key: 'Reply', label: 'Replies' },
  { key: 'Quote', label: 'Quotes' },
  { key: 'Repost', label: 'Reposts' },
];

const filteredNotifications = computed(() => {
  if (activeTab.value === 'All') {
    return notificationStore.notifications;
  }
  return notificationStore.notifications.filter((n) => n.type === activeTab.value);
});

function getAvatar(userId: number, imageUrl?: string | null): string {
  if (imageUrl) return imageUrl;
  return userId % 2 === 0
    ? 'https://images.unsplash.com/photo-1534528741775-53994a69daeb?w=120&auto=format&fit=crop&q=80'
    : 'https://images.unsplash.com/photo-1507003211169-0a1dd7228f2d?w=120&auto=format&fit=crop&q=80';
}

function formatDate(dateStr: string): string {
  try {
    const date = new Date(dateStr);
    const now = new Date();
    const diffSec = Math.floor((now.getTime() - date.getTime()) / 1000);
    if (diffSec < 60) return 'Just now';
    const diffMin = Math.floor(diffSec / 60);
    if (diffMin < 60) return `${diffMin}m`;
    const diffHours = Math.floor(diffMin / 60);
    if (diffHours < 24) return `${diffHours}h`;
    const diffDays = Math.floor(diffHours / 24);
    if (diffDays < 7) return `${diffDays}d`;
    return date.toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
  } catch {
    return dateStr;
  }
}

function getActionLabel(type: NotificationType): string {
  switch (type) {
    case 'Reply':
      return 'replied to your post';
    case 'Quote':
      return 'quoted your post';
    case 'Repost':
      return 'reposted your post';
  }
}

async function refresh() {
  if (!authStore.isAuthenticated) {
    router.replace('/login');
    return;
  }
  error.value = null;
  try {
    await notificationStore.loadNotifications();
  } catch (err: unknown) {
    const parsed = parseApiError(err);
    error.value = parsed.detail || parsed.message || 'Failed to load notifications.';
  }
}

async function handleMarkAllRead() {
  if (markingAll.value || notificationStore.unreadCount === 0) return;
  markingAll.value = true;
  try {
    await notificationStore.markAllAsRead();
  } catch (err: unknown) {
    const parsed = parseApiError(err);
    error.value = parsed.detail || parsed.message || 'Failed to mark notifications as read.';
  } finally {
    markingAll.value = false;
  }
}

async function openNotification(notification: NotificationResponse) {
  if (!notification.readAt) {
    void notificationStore.markAsRead(notification.id);
  }
  const destinationPostId = notification.sourcePost?.id ?? notification.targetPost.id;
  await router.push(`/post/${destinationPostId}`);
}

function goToActorProfile(actorId: number) {
  void router.push(`/profile/${actorId}`);
}

onMounted(() => {
  notificationStore.setViewingNotificationsPage(true);
  void refresh();
});

onUnmounted(() => {
  notificationStore.setViewingNotificationsPage(false);
});
</script>

<template>
  <main class="flex flex-col min-h-screen border-r border-neutral-800 w-full max-w-2xl text-white">
    <div class="sticky top-0 bg-black/80 backdrop-blur border-b border-neutral-800 z-20">
      <div class="flex items-center justify-between px-4 py-3">
        <h2 class="text-xl font-bold leading-tight">Notifications</h2>
        <div class="flex items-center gap-1.5">
          <button
            v-if="notificationStore.unreadCount > 0"
            type="button"
            @click="handleMarkAllRead"
            :disabled="markingAll"
            class="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full text-xs font-semibold text-sky-400 hover:bg-sky-500/10 transition-colors cursor-pointer disabled:opacity-50"
          >
            <Loader2 v-if="markingAll" class="w-3.5 h-3.5 animate-spin" />
            <CheckCheck v-else class="w-3.5 h-3.5" />
            <span>Mark all read</span>
          </button>
          <button
            type="button"
            @click="refresh"
            :disabled="notificationStore.loading"
            class="p-2 rounded-full hover:bg-neutral-800 text-neutral-400 hover:text-white transition-colors cursor-pointer disabled:opacity-50"
            title="Refresh notifications"
          >
            <RefreshCw :class="['w-4 h-4', notificationStore.loading ? 'animate-spin' : '']" />
          </button>
        </div>
      </div>

      <div class="grid grid-cols-4 border-t border-neutral-800/80">
        <button
          v-for="tab in tabs"
          :key="tab.key"
          type="button"
          @click="activeTab = tab.key"
          class="relative py-3 text-sm font-semibold text-center transition-colors hover:bg-neutral-900/60 cursor-pointer"
          :class="activeTab === tab.key ? 'text-white' : 'text-neutral-500'"
        >
          <span>{{ tab.label }}</span>
          <span
            v-if="activeTab === tab.key"
            class="absolute bottom-0 left-1/2 -translate-x-1/2 w-14 h-1 rounded-full bg-sky-500"
          ></span>
        </button>
      </div>
    </div>

    <div
      v-if="notificationStore.loading && notificationStore.notifications.length === 0"
      class="flex justify-center items-center py-20"
    >
      <Loader2 class="w-8 h-8 text-sky-500 animate-spin" />
    </div>

    <div v-else-if="error" class="p-8 text-center">
      <p class="text-sm text-red-400 mb-3">{{ error }}</p>
      <button
        type="button"
        @click="refresh"
        class="inline-flex items-center gap-2 px-4 py-2 rounded-full border border-neutral-700 hover:bg-neutral-800 text-xs font-semibold text-neutral-300 transition-colors cursor-pointer"
      >
        <RefreshCw class="w-3.5 h-3.5" />
        <span>Retry</span>
      </button>
    </div>

    <div
      v-else-if="filteredNotifications.length === 0"
      class="flex flex-col items-center justify-center p-12 text-center my-8"
    >
      <div class="w-16 h-16 rounded-full bg-neutral-900 border border-neutral-800 flex items-center justify-center mb-4">
        <Bell class="w-8 h-8 text-neutral-600" />
      </div>
      <h3 class="text-2xl font-extrabold mb-1">Nothing to see here — yet</h3>
      <p class="text-neutral-500 text-sm max-w-xs">
        When someone replies to, quotes, or reposts your posts, you’ll see it here in real time.
      </p>
    </div>

    <div v-else class="flex flex-col divide-y divide-neutral-800">
      <div
        v-for="item in filteredNotifications"
        :key="item.id"
        role="button"
        tabindex="0"
        @click="openNotification(item)"
        @keydown.enter.prevent="openNotification(item)"
        :class="[
          'w-full text-left px-4 py-3.5 hover:bg-neutral-900/60 transition-colors flex items-start gap-3 cursor-pointer',
          !item.readAt ? 'bg-sky-500/5' : ''
        ]"
      >
        <div class="w-8 flex justify-end pt-1 shrink-0">
          <MessageCircle v-if="item.type === 'Reply'" class="w-5 h-5 text-sky-400" />
          <Quote v-else-if="item.type === 'Quote'" class="w-5 h-5 text-violet-400" />
          <Repeat2 v-else class="w-5 h-5 text-emerald-400" />
        </div>

        <div class="flex flex-col flex-1 min-w-0 gap-1.5">
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2 min-w-0">
              <button
                type="button"
                @click.stop="goToActorProfile(item.actor.id)"
                class="shrink-0 cursor-pointer"
                :title="`View @${item.actor.username}`"
              >
                <img
                  :src="getAvatar(item.actor.id, item.actor.imageUrl)"
                  :alt="item.actor.username"
                  class="w-8 h-8 rounded-full object-cover bg-neutral-800 hover:opacity-90 transition-opacity"
                />
              </button>

              <p class="text-sm text-neutral-200 leading-snug truncate">
                <button
                  type="button"
                  @click.stop="goToActorProfile(item.actor.id)"
                  class="font-bold text-white hover:underline cursor-pointer"
                >
                  {{ item.actor.username }}
                </button>
                <span class="text-neutral-400"> {{ getActionLabel(item.type) }}</span>
              </p>
            </div>

            <div class="flex items-center gap-2 shrink-0">
              <span class="text-xs text-neutral-500">{{ formatDate(item.createdAt) }}</span>
              <span
                v-if="!item.readAt"
                class="w-2 h-2 rounded-full bg-sky-500"
                title="Unread"
              ></span>
            </div>
          </div>

          <template v-if="item.sourcePost">
            <p v-if="item.sourcePost.text" class="text-sm text-neutral-100 whitespace-pre-wrap break-words line-clamp-3">
              {{ item.sourcePost.text }}
            </p>
            <p v-else-if="item.sourcePost.imageUrl" class="inline-flex items-center gap-1.5 text-xs text-neutral-400">
              <ImageIcon class="w-3.5 h-3.5" />
              <span>Shared an image</span>
            </p>

            <div class="mt-0.5 px-3 py-2 rounded-xl border border-neutral-800 bg-neutral-950/80 text-xs text-neutral-400 line-clamp-2">
              <span v-if="item.targetPost.text">{{ item.targetPost.text }}</span>
              <span v-else-if="item.targetPost.imageUrl" class="inline-flex items-center gap-1">
                <ImageIcon class="w-3 h-3" />
                <span>Your post with an image</span>
              </span>
            </div>
          </template>

          <template v-else>
            <p v-if="item.targetPost.text" class="text-sm text-neutral-400 whitespace-pre-wrap break-words line-clamp-2">
              {{ item.targetPost.text }}
            </p>
            <p v-else-if="item.targetPost.imageUrl" class="inline-flex items-center gap-1.5 text-xs text-neutral-400">
              <ImageIcon class="w-3.5 h-3.5" />
              <span>Your post with an image</span>
            </p>
          </template>
        </div>
      </div>

      <div v-if="notificationStore.hasMore && activeTab === 'All'" class="p-4 flex justify-center">
        <button
          type="button"
          @click="notificationStore.loadOlderNotifications()"
          :disabled="notificationStore.loadingMore"
          class="inline-flex items-center gap-2 px-5 py-2 rounded-full border border-neutral-800 hover:bg-neutral-900 text-xs font-semibold text-sky-400 transition-colors cursor-pointer disabled:opacity-50"
        >
          <Loader2 v-if="notificationStore.loadingMore" class="w-3.5 h-3.5 animate-spin" />
          <span>{{ notificationStore.loadingMore ? 'Loading...' : 'Load older notifications' }}</span>
        </button>
      </div>
    </div>
  </main>
</template>