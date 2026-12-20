<script setup lang="ts">
import { onMounted, watch } from 'vue';
import { useRouter } from 'vue-router';
import { MessageCircle, Quote, Repeat2, X } from 'lucide-vue-next';
import Sidebar from '@/components/layout/Sidebar.vue';
import RightBar from '@/components/layout/RightBar.vue';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';
import { useNotificationStore } from '@/stores/notifications';
import type { NotificationResponse, NotificationType } from '@/types/api';

const router = useRouter();
const authStore = useAuthStore();
const chatStore = useChatStore();
const notificationStore = useNotificationStore();

function getToastActionLabel(type: NotificationType): string {
  switch (type) {
    case 'Reply':
      return 'replied to your post';
    case 'Quote':
      return 'quoted your post';
    case 'Repost':
      return 'reposted your post';
  }
}

function handleToastClick(notification: NotificationResponse) {
  notificationStore.dismissToast();
  if (!notification.readAt) {
    void notificationStore.markAsRead(notification.id);
  }
  const destinationPostId = notification.sourcePost?.id ?? notification.targetPost.id;
  void router.push(`/post/${destinationPostId}`);
}

watch(
  () => authStore.isAuthenticated,
  (authenticated) => {
    if (authenticated) {
      void chatStore.connect();
      void notificationStore.connect();
    } else {
      void chatStore.disconnect();
      void notificationStore.disconnect();
    }
  }
);

onMounted(async () => {
  const user = await authStore.fetchCurrentUser();
  if (user) {
    void chatStore.connect();
    void notificationStore.connect();
  }
});
</script>


<template>
  <div class="min-h-screen bg-black text-[#e7e9ea] flex justify-center selection:bg-sky-500 selection:text-white">
    <div class="flex w-full max-w-7xl justify-between">
      <Sidebar class="w-20 xl:w-64 shrink-0" />
      <div class="flex-1 flex justify-center max-w-2xl">
        <router-view />
      </div>
      <RightBar class="shrink-0" />
    </div>

    <Teleport to="body">
      <Transition
        enter-active-class="transition duration-200 ease-out"
        enter-from-class="opacity-0 translate-y-2"
        enter-to-class="opacity-100 translate-y-0"
        leave-active-class="transition duration-150 ease-in"
        leave-from-class="opacity-100 translate-y-0"
        leave-to-class="opacity-0 translate-y-2"
      >
        <div
          v-if="notificationStore.latestToast"
          role="status"
          aria-live="polite"
          @click="handleToastClick(notificationStore.latestToast)"
          class="fixed bottom-6 right-6 z-50 max-w-sm w-[calc(100vw-3rem)] bg-neutral-950 border border-neutral-800 hover:border-neutral-700 rounded-2xl p-3.5 shadow-2xl flex items-start gap-3 cursor-pointer transition-colors"
        >
          <div class="pt-0.5 shrink-0">
            <MessageCircle
              v-if="notificationStore.latestToast.type === 'Reply'"
              class="w-5 h-5 text-sky-400"
            />
            <Quote
              v-else-if="notificationStore.latestToast.type === 'Quote'"
              class="w-5 h-5 text-violet-400"
            />
            <Repeat2
              v-else
              class="w-5 h-5 text-emerald-400"
            />
          </div>

          <div class="flex-1 min-w-0">
            <p class="text-sm text-neutral-200 leading-snug">
              <span class="font-bold text-white">@{{ notificationStore.latestToast.actor.username }}</span>
              <span class="text-neutral-400"> {{ getToastActionLabel(notificationStore.latestToast.type) }}</span>
            </p>
            <p
              v-if="notificationStore.latestToast.sourcePost?.text || notificationStore.latestToast.targetPost.text"
              class="text-xs text-neutral-400 truncate mt-0.5"
            >
              {{ notificationStore.latestToast.sourcePost?.text || notificationStore.latestToast.targetPost.text }}
            </p>
          </div>

          <button
            type="button"
            @click.stop="notificationStore.dismissToast()"
            class="p-1 rounded-full hover:bg-neutral-800 text-neutral-500 hover:text-white transition-colors cursor-pointer shrink-0"
            aria-label="Dismiss notification"
          >
            <X class="w-4 h-4" />
          </button>
        </div>
      </Transition>
    </Teleport>
  </div>
</template>