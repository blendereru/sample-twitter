<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { ArrowLeft, Loader2, Send, Check, CheckCheck, Copy, Clock, Pencil, Trash2, X } from 'lucide-vue-next';
import { useAuthStore } from '@/stores/auth';
import { useChatStore } from '@/stores/chat';
import { parseApiError } from '@/api/client';
import type { MessageResponse } from '@/types/api';

const route = useRoute();
const router = useRouter();
const authStore = useAuthStore();
const chatStore = useChatStore();

const conversationId = computed(() => Number(route.params.id));
const conversation = computed(() =>
  chatStore.conversations.find((c) => c.id === conversationId.value) ?? null
);
const messages = computed(() => chatStore.messagesByConversation[conversationId.value] ?? []);
const hasMore = computed(() => Boolean(chatStore.hasMoreByConversation[conversationId.value]));
const isOtherTyping = computed(() => Boolean(chatStore.typingByConversation[conversationId.value]));

const messageText = ref('');
const sending = ref(false);
const loadingOlder = ref(false);
const error = ref<string | null>(null);
const sendError = ref<string | null>(null);
const bottomAnchorRef = ref<HTMLElement | null>(null);
const composerInputRef = ref<HTMLTextAreaElement | null>(null);
const activeMenuMessageId = ref<number | null>(null);
const loadingMessageDetailsId = ref<number | null>(null);
const toastMessage = ref<string | null>(null);
let toastTimer: ReturnType<typeof setTimeout> | null = null;
const editingMessage = ref<MessageResponse | null>(null);
const deletingMessage = ref<MessageResponse | null>(null);
const isDeleting = ref(false);
const deleteError = ref<string | null>(null);

const remainingChars = computed(() => 1000 - messageText.value.length);
const canSend = computed(() =>
  messageText.value.trim().length > 0 && remainingChars.value >= 0 && !sending.value
);

function getAvatar(userId: number, imageUrl?: string | null): string {
  if (imageUrl) return imageUrl;
  return userId % 2 === 0
    ? 'https://images.unsplash.com/photo-1534528741775-53994a69daeb?w=120&auto=format&fit=crop&q=80'
    : 'https://images.unsplash.com/photo-1507003211169-0a1dd7228f2d?w=120&auto=format&fit=crop&q=80';
}

function formatMessageTime(dateStr: string): string {
  try {
    return new Date(dateStr).toLocaleTimeString('en-US', {
      hour: 'numeric',
      minute: '2-digit',
    });
  } catch {
    return '';
  }
}

function formatFullReadTime(dateStr: string): string {
  try {
    const date = new Date(dateStr);
    const now = new Date();
    const isSameDay =
      date.getFullYear() === now.getFullYear() &&
      date.getMonth() === now.getMonth() &&
      date.getDate() === now.getDate();

    const timePart = date.toLocaleTimeString('en-US', {
      hour: 'numeric',
      minute: '2-digit',
    });

    if (isSameDay) {
      return `Today at ${timePart}`;
    }

    const datePart = date.toLocaleDateString('en-US', {
      month: 'short',
      day: 'numeric',
    });
    return `${datePart}, ${timePart}`;
  } catch {
    return dateStr;
  }
}

function getMessageReadAt(msg: MessageResponse): string | null {
  return msg.readAt ?? null;
}

function isMessageReadByOther(msg: MessageResponse): boolean {
  return getMessageReadAt(msg) !== null;
}

async function toggleMessageMenu(messageId: number, pending?: boolean) {
  if (pending) return;

  if (activeMenuMessageId.value === messageId) {
    activeMenuMessageId.value = null;
    return;
  }

  activeMenuMessageId.value = messageId;
  loadingMessageDetailsId.value = messageId;
  try {
    await chatStore.refreshMessage(conversationId.value, messageId);
  } finally {
    if (loadingMessageDetailsId.value === messageId) {
      loadingMessageDetailsId.value = null;
    }
  }
}

function closeMessageMenu() {
  activeMenuMessageId.value = null;
}

async function startEditing(msg: MessageResponse) {
  editingMessage.value = msg;
  messageText.value = msg.text;
  sendError.value = null;
  closeMessageMenu();
  await nextTick();
  composerInputRef.value?.focus();
}

function cancelEditing() {
  editingMessage.value = null;
  messageText.value = '';
  sendError.value = null;
}

function requestDelete(msg: MessageResponse) {
  deletingMessage.value = msg;
  deleteError.value = null;
  closeMessageMenu();
}

function cancelDelete() {
  if (isDeleting.value) return;
  deletingMessage.value = null;
  deleteError.value = null;
}

async function confirmDelete() {
  const target = deletingMessage.value;
  if (!target || isDeleting.value) return;

  isDeleting.value = true;
  deleteError.value = null;
  try {
    await chatStore.deleteMessage(conversationId.value, target.id);
    if (editingMessage.value?.id === target.id) {
      cancelEditing();
    }
    deletingMessage.value = null;
  } catch (err: unknown) {
    const parsed = parseApiError(err);
    if (parsed.status === 404) {
      if (editingMessage.value?.id === target.id) {
        cancelEditing();
      }
      deletingMessage.value = null;
    } else {
      deleteError.value = parsed.detail || parsed.message || 'Failed to delete message.';
    }
  } finally {
    isDeleting.value = false;
  }
}

function showToast(message: string) {
  toastMessage.value = message;
  if (toastTimer) {
    clearTimeout(toastTimer);
  }
  toastTimer = setTimeout(() => {
    toastMessage.value = null;
    toastTimer = null;
  }, 2000);
}

async function copyMessageText(msg: MessageResponse) {
  try {
    await navigator.clipboard.writeText(msg.text);
    showToast('Text copied to clipboard');
  } catch {
    showToast('Failed to copy text');
  } finally {
    closeMessageMenu();
  }
}

function handleKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    if (deletingMessage.value !== null) {
      cancelDelete();
    } else if (activeMenuMessageId.value !== null) {
      closeMessageMenu();
    } else if (editingMessage.value !== null) {
      cancelEditing();
    }
  }
}

async function scrollToBottom() {
  await nextTick();
  bottomAnchorRef.value?.scrollIntoView({ behavior: 'smooth' });
}

async function loadThread(id: number) {
  if (!authStore.isAuthenticated) {
    router.replace('/login');
    return;
  }
  if (!id || Number.isNaN(id)) {
    error.value = 'Invalid conversation.';
    return;
  }

  error.value = null;
  try {
    await chatStore.openConversation(id);
    await scrollToBottom();
  } catch (err: unknown) {
    const parsed = parseApiError(err);
    error.value = parsed.detail || parsed.message || 'Failed to load conversation.';
  }
}

async function handleLoadOlder() {
  if (loadingOlder.value) return;
  loadingOlder.value = true;
  try {
    await chatStore.loadOlderMessages(conversationId.value);
  } finally {
    loadingOlder.value = false;
  }
}

function handleInput() {
  if (!editingMessage.value && messageText.value.trim().length > 0) {
    chatStore.notifyTyping(conversationId.value);
  }
}

async function handleSend() {
  if (!canSend.value) return;

  const targetEdit = editingMessage.value;
  if (targetEdit) {
    const trimmed = messageText.value.trim();
    if (trimmed === targetEdit.text) {
      cancelEditing();
      return;
    }

    sending.value = true;
    sendError.value = null;
    try {
      await chatStore.editMessage(conversationId.value, targetEdit.id, trimmed);
      editingMessage.value = null;
      messageText.value = '';
    } catch (err: unknown) {
      const parsed = parseApiError(err);
      sendError.value = parsed.detail || parsed.message || 'Failed to edit message.';
    } finally {
      sending.value = false;
    }
    return;
  }

  const textToSend = messageText.value;
  messageText.value = '';
  sending.value = true;
  sendError.value = null;

  try {
    await chatStore.sendMessage(conversationId.value, textToSend);
    await scrollToBottom();
  } catch (err: unknown) {
    messageText.value = textToSend;
    const parsed = parseApiError(err);
    sendError.value = parsed.detail || parsed.message || 'Failed to send message.';
  } finally {
    sending.value = false;
  }
}

watch(
  () => messages.value.length,
  (newLen, oldLen) => {
    if (newLen > oldLen && !loadingOlder.value) {
      void scrollToBottom();
    }
    if (editingMessage.value && !messages.value.some((m) => m.id === editingMessage.value?.id)) {
      cancelEditing();
    }
    if (deletingMessage.value && !messages.value.some((m) => m.id === deletingMessage.value?.id)) {
      deletingMessage.value = null;
      deleteError.value = null;
    }
    if (
      activeMenuMessageId.value !== null &&
      !messages.value.some((m) => m.id === activeMenuMessageId.value)
    ) {
      activeMenuMessageId.value = null;
    }
  }
);

watch(
  conversationId,
  (newId, oldId) => {
    if (oldId) {
      chatStore.closeConversation(oldId);
    }
    cancelEditing();
    deletingMessage.value = null;
    deleteError.value = null;
    void loadThread(newId);
  }
);

onMounted(() => {
  window.addEventListener('click', closeMessageMenu);
  window.addEventListener('keydown', handleKeydown);
  void loadThread(conversationId.value);
});

onUnmounted(() => {
  if (toastTimer) {
    clearTimeout(toastTimer);
    toastTimer = null;
  }
  window.removeEventListener('click', closeMessageMenu);
  window.removeEventListener('keydown', handleKeydown);
  chatStore.closeConversation(conversationId.value);
});
</script>

<template>
  <main class="flex flex-col h-screen border-r border-neutral-800 w-full max-w-2xl text-white">
    <!-- Header -->
    <div class="sticky top-0 bg-black/80 backdrop-blur border-b border-neutral-800 z-20 flex items-center gap-3 px-4 py-3 shrink-0">
      <button
        type="button"
        @click="router.push('/messages')"
        class="p-2 rounded-full hover:bg-neutral-800 transition-colors cursor-pointer"
        title="Back to messages"
      >
        <ArrowLeft class="w-5 h-5 text-white" />
      </button>

      <template v-if="conversation">
        <img
          :src="getAvatar(conversation.otherParticipant.id, conversation.otherParticipant.imageUrl)"
          @click="router.push(`/profile/${conversation.otherParticipant.id}`)"
          alt="Avatar"
          class="w-9 h-9 rounded-full object-cover bg-neutral-800 cursor-pointer"
        />
        <div class="flex flex-col min-w-0">
          <span
            @click="router.push(`/profile/${conversation.otherParticipant.id}`)"
            class="font-bold text-white leading-tight truncate hover:underline cursor-pointer"
          >
            {{ conversation.otherParticipant.username }}
          </span>
          <span class="text-xs text-neutral-500 truncate">
            @{{ conversation.otherParticipant.username }}
          </span>
        </div>
      </template>
      <h2 v-else class="text-lg font-bold">Conversation</h2>
    </div>

    <!-- Error / Loading -->
    <div v-if="chatStore.loadingMessages && messages.length === 0" class="flex-1 flex justify-center items-center">
      <Loader2 class="w-8 h-8 text-sky-500 animate-spin" />
    </div>

    <div v-else-if="error" class="flex-1 flex flex-col items-center justify-center p-8 text-center">
      <p class="text-sm text-red-400 mb-4">{{ error }}</p>
      <button
        type="button"
        @click="router.push('/messages')"
        class="px-4 py-2 rounded-full bg-neutral-800 hover:bg-neutral-700 text-sm font-semibold cursor-pointer"
      >
        Back to Inbox
      </button>
    </div>

    <!-- Messages Scroll Area -->
    <div v-else class="flex-1 overflow-y-auto px-4 py-4 flex flex-col gap-2.5">
      <div v-if="hasMore" class="flex justify-center pb-2">
        <button
          type="button"
          @click="handleLoadOlder"
          :disabled="loadingOlder"
          class="px-4 py-1.5 rounded-full border border-neutral-700 hover:bg-neutral-900 text-xs font-semibold text-neutral-300 transition-colors cursor-pointer disabled:opacity-50 flex items-center gap-1.5"
        >
          <Loader2 v-if="loadingOlder" class="w-3.5 h-3.5 animate-spin" />
          <span>Load older messages</span>
        </button>
      </div>

      <div v-if="messages.length === 0" class="flex-1 flex items-center justify-center text-neutral-500 text-sm">
        Say hello to start the conversation.
      </div>

      <div
        v-for="msg in messages"
        :key="msg.id"
        :class="[
          'relative flex flex-col max-w-[78%]',
          msg.senderId === authStore.currentUserId ? 'self-end items-end' : 'self-start items-start'
        ]"
      >
        <div
          @click.stop="toggleMessageMenu(msg.id, msg.pending)"
          :class="[
            'px-3.5 py-2.5 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap break-words transition-all',
            msg.senderId === authStore.currentUserId
              ? 'bg-sky-500 text-white rounded-br-sm'
              : 'bg-neutral-800 text-neutral-100 rounded-bl-sm',
            msg.pending ? 'opacity-70' : 'cursor-pointer hover:brightness-110',
            activeMenuMessageId === msg.id || editingMessage?.id === msg.id ? 'ring-2 ring-white/40' : ''
          ]"
        >
          {{ msg.text }}
        </div>

        <!-- Message Actions Dropdown -->
        <div
          v-if="activeMenuMessageId === msg.id"
          @click.stop
          :class="[
            'mt-1.5 z-30 min-w-[220px] bg-black border border-neutral-800 rounded-2xl shadow-2xl py-1.5 overflow-hidden select-none',
            msg.senderId === authStore.currentUserId ? 'self-end' : 'self-start'
          ]"
        >
          <div class="px-3.5 py-2 text-xs flex items-center gap-2.5 border-b border-neutral-800/80">
            <Clock class="w-4 h-4 text-neutral-400 shrink-0" />
            <div class="flex flex-col flex-1 min-w-0">
              <span class="font-semibold text-neutral-200">Sent</span>
              <span class="text-neutral-400">{{ formatFullReadTime(msg.sentAt) }}</span>
            </div>
            <Loader2
              v-if="loadingMessageDetailsId === msg.id"
              class="w-3.5 h-3.5 text-neutral-500 animate-spin shrink-0"
            />
          </div>

          <div
            v-if="msg.editedAt"
            class="px-3.5 py-2 text-xs flex items-center gap-2.5 border-b border-neutral-800/80"
          >
            <Pencil class="w-4 h-4 text-neutral-400 shrink-0" />
            <div class="flex flex-col flex-1 min-w-0">
              <span class="font-semibold text-neutral-200">Edited</span>
              <span class="text-neutral-400">{{ formatFullReadTime(msg.editedAt) }}</span>
            </div>
          </div>

          <div
            v-if="msg.senderId === authStore.currentUserId"
            class="px-3.5 py-2 text-xs flex items-center gap-2.5 border-b border-neutral-800/80"
          >
            <template v-if="getMessageReadAt(msg)">
              <CheckCheck class="w-4 h-4 text-sky-400 shrink-0" />
              <div class="flex flex-col">
                <span class="font-semibold text-white">
                  Read by @{{ conversation?.otherParticipant.username || 'user' }}
                </span>
                <span class="text-neutral-400">
                  {{ formatFullReadTime(getMessageReadAt(msg)!) }}
                </span>
              </div>
            </template>
            <template v-else>
              <Check class="w-4 h-4 text-neutral-500 shrink-0" />
              <div class="flex flex-col">
                <span class="font-semibold text-neutral-300">Delivered</span>
                <span class="text-neutral-500">Not read yet</span>
              </div>
            </template>
          </div>

          <div
            v-else
            class="px-3.5 py-2 text-xs flex items-center gap-2.5 border-b border-neutral-800/80"
          >
            <template v-if="getMessageReadAt(msg)">
              <CheckCheck class="w-4 h-4 text-sky-400 shrink-0" />
              <div class="flex flex-col">
                <span class="font-semibold text-white">Read by you</span>
                <span class="text-neutral-400">
                  {{ formatFullReadTime(getMessageReadAt(msg)!) }}
                </span>
              </div>
            </template>
            <template v-else>
              <Check class="w-4 h-4 text-neutral-500 shrink-0" />
              <div class="flex flex-col">
                <span class="font-semibold text-neutral-300">Unread</span>
                <span class="text-neutral-500">Not read yet</span>
              </div>
            </template>
          </div>

          <button
            v-if="msg.senderId === authStore.currentUserId && !msg.pending"
            type="button"
            @click="startEditing(msg)"
            class="w-full px-3.5 py-2 text-left text-xs text-neutral-200 hover:bg-neutral-900 flex items-center gap-2.5 transition-colors font-medium cursor-pointer"
          >
            <Pencil class="w-3.5 h-3.5 text-neutral-400" />
            <span>Edit message</span>
          </button>

          <button
            type="button"
            @click="copyMessageText(msg)"
            class="w-full px-3.5 py-2 text-left text-xs text-neutral-200 hover:bg-neutral-900 flex items-center gap-2.5 transition-colors font-medium cursor-pointer"
          >
            <Copy class="w-3.5 h-3.5 text-neutral-400" />
            <span>Copy text</span>
          </button>

          <button
            v-if="msg.senderId === authStore.currentUserId && !msg.pending"
            type="button"
            @click="requestDelete(msg)"
            class="w-full px-3.5 py-2 text-left text-xs text-red-400 hover:bg-red-500/10 flex items-center gap-2.5 transition-colors font-medium cursor-pointer border-t border-neutral-800/80"
          >
            <Trash2 class="w-3.5 h-3.5 text-red-400" />
            <span>Delete message</span>
          </button>
        </div>

        <div class="flex items-center gap-1 mt-0.5 px-1 text-[11px] text-neutral-500">
          <span>{{ msg.pending ? 'Sending...' : formatMessageTime(msg.sentAt) }}</span>
          <span v-if="msg.editedAt && !msg.pending">· Edited</span>
          <template v-if="msg.senderId === authStore.currentUserId && !msg.pending">
            <CheckCheck v-if="isMessageReadByOther(msg)" class="w-3.5 h-3.5 text-sky-400" />
            <Check v-else class="w-3.5 h-3.5 text-neutral-500" />
          </template>
        </div>
      </div>

      <div v-if="isOtherTyping" class="self-start text-xs text-sky-400 italic px-2 py-1">
        {{ conversation?.otherParticipant.username || 'User' }} is typing...
      </div>

      <div ref="bottomAnchorRef"></div>
    </div>

    <!-- Composer -->
    <div class="border-t border-neutral-800 p-3 bg-black shrink-0">
      <div
        v-if="editingMessage"
        class="flex items-center justify-between gap-2 mb-2 px-3 py-2 rounded-xl bg-neutral-900/90 border border-neutral-800 text-xs"
      >
        <div class="flex items-center gap-2 min-w-0">
          <Pencil class="w-3.5 h-3.5 text-sky-400 shrink-0" />
          <div class="min-w-0">
            <div class="font-semibold text-sky-400">Editing message</div>
            <div class="text-neutral-400 truncate">{{ editingMessage.text }}</div>
          </div>
        </div>
        <button
          type="button"
          @click="cancelEditing"
          class="p-1 rounded-full hover:bg-neutral-800 text-neutral-400 hover:text-white transition-colors cursor-pointer shrink-0"
          title="Cancel editing"
        >
          <X class="w-4 h-4" />
        </button>
      </div>
      <div v-if="sendError" class="text-xs text-red-400 mb-2 px-1">
        {{ sendError }}
      </div>
      <form @submit.prevent="handleSend" class="flex items-end gap-2">
        <textarea
          ref="composerInputRef"
          v-model="messageText"
          @input="handleInput"
          @keydown.enter.exact.prevent="handleSend"
          rows="1"
          :placeholder="editingMessage ? 'Edit message' : 'Start a new message'"
          class="flex-1 bg-neutral-900 border border-neutral-800 rounded-2xl px-4 py-2.5 text-sm text-white placeholder-neutral-500 resize-none focus:outline-none focus:border-sky-500 max-h-32"
        ></textarea>

        <button
          type="submit"
          :disabled="!canSend"
          class="p-2.5 rounded-full bg-sky-500 hover:bg-sky-400 text-white transition-colors disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer shrink-0"
          :title="editingMessage ? 'Save edit' : 'Send'"
        >
          <Loader2 v-if="sending" class="w-4 h-4 animate-spin" />
          <Check v-else-if="editingMessage" class="w-4 h-4" />
          <Send v-else class="w-4 h-4" />
        </button>
      </form>
      <div v-if="messageText.length > 900" class="text-right text-xs mt-1 pr-12" :class="remainingChars < 0 ? 'text-red-500 font-bold' : 'text-neutral-500'">
        {{ remainingChars }}
      </div>
    </div>

    <!-- Delete Confirmation Modal -->
    <Teleport to="body">
      <div
        v-if="deletingMessage"
        class="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/75 backdrop-blur-xs transition-opacity"
        @click="cancelDelete"
      >
        <div
          class="bg-black border border-neutral-800 rounded-2xl max-w-xs w-full p-6 flex flex-col gap-3 shadow-2xl"
          @click.stop
        >
          <h3 class="text-xl font-extrabold text-white leading-tight">Delete message?</h3>
          <p class="text-sm text-neutral-500 leading-relaxed">
            This can’t be undone and the message will be permanently removed for both participants.
          </p>

          <div v-if="deleteError" class="text-xs text-red-400 bg-red-950/40 border border-red-800/80 rounded-lg p-2.5 mt-1">
            {{ deleteError }}
          </div>

          <div class="flex flex-col gap-2.5 mt-2">
            <button
              type="button"
              @click="confirmDelete"
              :disabled="isDeleting"
              class="w-full py-2.5 rounded-full font-bold text-sm bg-red-600 hover:bg-red-500 text-white transition-colors disabled:opacity-50 flex items-center justify-center gap-2 shadow-sm cursor-pointer"
            >
              <Loader2 v-if="isDeleting" class="w-4 h-4 animate-spin" />
              <span>{{ isDeleting ? 'Deleting...' : 'Delete' }}</span>
            </button>

            <button
              type="button"
              @click="cancelDelete"
              :disabled="isDeleting"
              class="w-full py-2.5 rounded-full font-bold text-sm bg-transparent border border-neutral-700 hover:bg-neutral-900 text-white transition-colors disabled:opacity-50 cursor-pointer"
            >
              Cancel
            </button>
          </div>
        </div>
      </div>
    </Teleport>

    <!-- Toast Notification -->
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
          v-if="toastMessage"
          role="status"
          aria-live="polite"
          class="fixed bottom-6 left-1/2 -translate-x-1/2 z-50 pointer-events-none flex items-center gap-2 px-4 py-2.5 rounded-full bg-sky-500 text-white text-sm font-semibold shadow-lg"
        >
          <Check class="w-4 h-4 shrink-0" />
          <span>{{ toastMessage }}</span>
        </div>
      </Transition>
    </Teleport>
  </main>
</template>