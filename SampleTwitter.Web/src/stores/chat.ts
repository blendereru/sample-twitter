import { defineStore } from 'pinia';
import { ref, computed } from 'vue';
import {
  deleteMessage as apiDeleteMessage,
  editMessage as apiEditMessage,
  getConversations,
  getMessage as apiGetMessage,
  getMessages,
  markConversationAsRead,
  sendMessage as apiSendMessage,
  startConversation as apiStartConversation,
} from '@/api/conversations';
import { chatConnection } from '@/realtime/chatConnection';
import { useAuthStore } from '@/stores/auth';
import type {
  ConversationReadDto,
  ConversationResponse,
  MessageDeletedDto,
  MessageResponse,
  TypingDto,
} from '@/types/api';

export const useChatStore = defineStore('chat', () => {
  const authStore = useAuthStore();

  const conversations = ref<ConversationResponse[]>([]);
  const messagesByConversation = ref<Record<number, MessageResponse[]>>({});
  const hasMoreByConversation = ref<Record<number, boolean>>({});
  const typingByConversation = ref<Record<number, boolean>>({});
  const activeConversationId = ref<number | null>(null);
  const loadingInbox = ref(false);
  const loadingMessages = ref(false);

  const typingTimers = new Map<number, ReturnType<typeof setTimeout>>();
  const lastTypingSentAt = new Map<number, number>();
  let listenersBound = false;
  let nextTempId = -1;

  const totalUnreadCount = computed(() =>
    conversations.value.reduce((sum, conv) => sum + (conv.unreadCount || 0), 0)
  );

  function isTabHidden(): boolean {
    return typeof document !== 'undefined' && document.visibilityState === 'hidden';
  }

  function hasUnreadMessages(conversationId: number): boolean {
    const conv = conversations.value.find((c) => c.id === conversationId);
    if (conv && conv.unreadCount > 0) {
      return true;
    }

    const list = messagesByConversation.value[conversationId];
    if (list) {
      return list.some(
        (m) => m.id > 0 && m.senderId !== authStore.currentUserId && !m.readAt
      );
    }

    return false;
  }

  function handleVisibilityChange() {
    if (isTabHidden()) return;
    const activeId = activeConversationId.value;
    if (activeId !== null && hasUnreadMessages(activeId)) {
      void markAsRead(activeId);
    }
  }

  function bindRealtimeListeners() {
    if (listenersBound) return;
    listenersBound = true;

    chatConnection.onMessageReceived(handleIncomingMessage);
    chatConnection.onMessageEdited(handleMessageEdited);
    chatConnection.onMessageDeleted(handleMessageDeleted);
    chatConnection.onConversationRead(handleConversationRead);
    chatConnection.onTypingStarted(handleTypingStarted);
    chatConnection.onReconnected(() => {
      void catchUpAfterReconnect();
    });
  }

  async function connect() {
    if (!authStore.isAuthenticated) return;
    bindRealtimeListeners();
    if (typeof document !== 'undefined') {
      document.addEventListener('visibilitychange', handleVisibilityChange);
    }
    await chatConnection.start();
    await loadConversations();
  }

  async function disconnect() {
    if (typeof document !== 'undefined') {
      document.removeEventListener('visibilitychange', handleVisibilityChange);
    }
    await chatConnection.stop();
    conversations.value = [];
    messagesByConversation.value = {};
    hasMoreByConversation.value = {};
    typingByConversation.value = {};
    activeConversationId.value = null;
    for (const timer of typingTimers.values()) {
      clearTimeout(timer);
    }
    typingTimers.clear();
  }

  async function loadConversations() {
    if (!authStore.isAuthenticated) return;
    loadingInbox.value = true;
    try {
      conversations.value = await getConversations();
    } finally {
      loadingInbox.value = false;
    }
  }

  async function startOrOpenConversation(recipientId: number): Promise<ConversationResponse> {
    const conv = await apiStartConversation(recipientId);
    const existing = conversations.value.find((c) => c.id === conv.id);
    if (!existing) {
      conversations.value.unshift(conv);
    }
    return conv;
  }

  async function openConversation(conversationId: number) {
    activeConversationId.value = conversationId;
    if (typeof document !== 'undefined') {
      document.addEventListener('visibilitychange', handleVisibilityChange);
    }
    loadingMessages.value = true;
    try {
      if (!conversations.value.some((c) => c.id === conversationId)) {
        await loadConversations();
      }
      const newestFirst = await getMessages(conversationId, { limit: 30 });
      messagesByConversation.value[conversationId] = [...newestFirst].reverse();
      hasMoreByConversation.value[conversationId] = newestFirst.length >= 30;
      if (!isTabHidden() && hasUnreadMessages(conversationId)) {
        await markAsRead(conversationId);
      }
    } finally {
      loadingMessages.value = false;
    }
  }

  function closeConversation(conversationId: number) {
    if (activeConversationId.value === conversationId) {
      activeConversationId.value = null;
    }
  }

  async function loadOlderMessages(conversationId: number) {
    const existing = messagesByConversation.value[conversationId] || [];
    const oldestReal = existing.find((m) => m.id > 0);
    if (!oldestReal) return;

    const olderNewestFirst = await getMessages(conversationId, {
      before: oldestReal.id,
      limit: 30,
    });
    hasMoreByConversation.value[conversationId] = olderNewestFirst.length >= 30;

    if (olderNewestFirst.length === 0) return;

    const existingIds = new Set(existing.map((m) => m.id));
    const toPrepend = [...olderNewestFirst].reverse().filter((m) => !existingIds.has(m.id));
    messagesByConversation.value[conversationId] = [...toPrepend, ...existing];
  }

  async function sendMessage(conversationId: number, rawText: string): Promise<MessageResponse> {
    const trimmed = rawText.trim();
    const tempId = nextTempId--;
    const pendingMessage: MessageResponse = {
      id: tempId,
      conversationId,
      senderId: authStore.currentUserId ?? 0,
      senderUsername: authStore.currentUsername ?? 'You',
      text: trimmed,
      sentAt: new Date().toISOString(),
      pending: true,
    };

    const list = messagesByConversation.value[conversationId] ?? [];
    messagesByConversation.value[conversationId] = [...list, pendingMessage];

    try {
      const saved = await apiSendMessage(conversationId, trimmed);
      replaceOrAppendMessage(conversationId, tempId, saved);
      updateConversationPreview(saved, false);
      return saved;
    } catch (err) {
      messagesByConversation.value[conversationId] = (
        messagesByConversation.value[conversationId] ?? []
      ).filter((m) => m.id !== tempId);
      throw err;
    }
  }

  async function markAsRead(conversationId: number) {
    const listBefore = messagesByConversation.value[conversationId] ?? [];
    const unreadIdsBefore = new Set(
      listBefore
        .filter((m) => m.id > 0 && m.senderId !== authStore.currentUserId && !m.readAt)
        .map((m) => m.id)
    );

    try {
      await markConversationAsRead(conversationId);
      const readAtIso = new Date().toISOString();
      const listAfter = messagesByConversation.value[conversationId];
      if (listAfter) {
        for (const msg of listAfter) {
          if (unreadIdsBefore.has(msg.id) && !msg.readAt) {
            msg.readAt = readAtIso;
          }
        }
      }

      const conv = conversations.value.find((c) => c.id === conversationId);
      if (conv) {
        if (
          conv.lastMessage &&
          unreadIdsBefore.has(conv.lastMessage.id) &&
          !conv.lastMessage.readAt
        ) {
          conv.lastMessage.readAt = readAtIso;
        }
        const remainingUnread = listAfter
          ? listAfter.filter(
              (m) => m.id > 0 && m.senderId !== authStore.currentUserId && !m.readAt
            ).length
          : 0;
        conv.unreadCount = remainingUnread;
      }
    } catch {
      // Non-fatal if conversation cannot be marked read immediately.
    }
  }

  function notifyTyping(conversationId: number) {
    const now = Date.now();
    const last = lastTypingSentAt.get(conversationId) ?? 0;
    if (now - last < 2000) return;
    lastTypingSentAt.set(conversationId, now);
    void chatConnection.sendTyping(conversationId);
  }

  function replaceOrAppendMessage(
    conversationId: number,
    tempId: number | null,
    message: MessageResponse
  ) {
    const list = messagesByConversation.value[conversationId] ?? [];
    const alreadyExists = list.some((m) => m.id === message.id);

    if (tempId !== null) {
      if (alreadyExists) {
        messagesByConversation.value[conversationId] = list.filter((m) => m.id !== tempId);
      } else {
        messagesByConversation.value[conversationId] = list.map((m) =>
          m.id === tempId ? message : m
        );
      }
      return;
    }

    if (!alreadyExists) {
      messagesByConversation.value[conversationId] = [...list, message];
    }
  }

  function updateConversationPreview(message: MessageResponse, incrementUnread: boolean) {
    const idx = conversations.value.findIndex((c) => c.id === message.conversationId);
    if (idx === -1) {
      void loadConversations();
      return;
    }

    const conv = conversations.value[idx];
    conv.lastMessage = message;
    conv.lastMessageAt = message.sentAt;
    if (incrementUnread) {
      conv.unreadCount = (conv.unreadCount || 0) + 1;
    }

    if (idx > 0) {
      conversations.value.splice(idx, 1);
      conversations.value.unshift(conv);
    }
  }

  function handleIncomingMessage(message: MessageResponse) {
    const isFromOther = message.senderId !== authStore.currentUserId;
    const isActivelyViewing =
      activeConversationId.value === message.conversationId && !isTabHidden();

    if (messagesByConversation.value[message.conversationId]) {
      replaceOrAppendMessage(message.conversationId, null, message);
    }

    if (typingByConversation.value[message.conversationId]) {
      typingByConversation.value[message.conversationId] = false;
    }

    updateConversationPreview(message, isFromOther && !isActivelyViewing);

    if (isFromOther && isActivelyViewing) {
      void markAsRead(message.conversationId);
    }
  }

  function handleConversationRead(receipt: ConversationReadDto) {
    if (receipt.readerId === authStore.currentUserId) return;

    const readTime = new Date(receipt.readAt).getTime();

    const conv = conversations.value.find((c) => c.id === receipt.conversationId);
    if (
      conv?.lastMessage &&
      conv.lastMessage.senderId !== receipt.readerId &&
      !conv.lastMessage.readAt &&
      new Date(conv.lastMessage.sentAt).getTime() <= readTime
    ) {
      conv.lastMessage.readAt = receipt.readAt;
    }

    const list = messagesByConversation.value[receipt.conversationId];
    if (list) {
      for (const msg of list) {
        if (
          msg.senderId !== receipt.readerId &&
          !msg.readAt &&
          new Date(msg.sentAt).getTime() <= readTime
        ) {
          msg.readAt = receipt.readAt;
        }
      }
    }
  }

  function handleTypingStarted(typing: TypingDto) {
    if (typing.userId === authStore.currentUserId) return;
    typingByConversation.value[typing.conversationId] = true;

    const existingTimer = typingTimers.get(typing.conversationId);
    if (existingTimer) clearTimeout(existingTimer);

    const timer = setTimeout(() => {
      typingByConversation.value[typing.conversationId] = false;
      typingTimers.delete(typing.conversationId);
    }, 3000);

    typingTimers.set(typing.conversationId, timer);
  }

  async function catchUpAfterReconnect() {
    await loadConversations();

    const activeId = activeConversationId.value;
    if (!activeId) return;

    const existing = messagesByConversation.value[activeId] ?? [];
    const lastReal = [...existing].reverse().find((m) => m.id > 0);
    if (!lastReal) {
      await openConversation(activeId);
      return;
    }

    try {
      const missed = await getMessages(activeId, { after: lastReal.id, limit: 50 });
      for (const msg of missed) {
        replaceOrAppendMessage(activeId, null, msg);
      }
      if (!isTabHidden() && hasUnreadMessages(activeId)) {
        await markAsRead(activeId);
      }
    } catch {
      // Ignore catch-up errors if conversation is no longer accessible.
    }
  }

  function applyMessageUpdate(updated: MessageResponse) {
    const list = messagesByConversation.value[updated.conversationId];
    if (list) {
      const idx = list.findIndex((m) => m.id === updated.id);
      if (idx !== -1) {
        messagesByConversation.value[updated.conversationId] = list.map((m) =>
          m.id === updated.id ? updated : m
        );
      }
    }

    const conv = conversations.value.find((c) => c.id === updated.conversationId);
    if (conv?.lastMessage && conv.lastMessage.id === updated.id) {
      conv.lastMessage = updated;
    }
  }

  function handleMessageEdited(updated: MessageResponse) {
    applyMessageUpdate(updated);
  }

  async function editMessage(
    conversationId: number,
    messageId: number,
    rawText: string
  ): Promise<MessageResponse> {
    const trimmed = rawText.trim();
    const updated = await apiEditMessage(conversationId, messageId, trimmed);
    applyMessageUpdate(updated);
    return updated;
  }

  function sortConversations() {
    conversations.value.sort((a, b) => {
      const timeA = new Date(a.lastMessageAt ?? a.createdAt).getTime();
      const timeB = new Date(b.lastMessageAt ?? b.createdAt).getTime();
      if (timeB !== timeA) return timeB - timeA;
      return b.id - a.id;
    });
  }

  function handleMessageDeleted(deleted: MessageDeletedDto) {
    const list = messagesByConversation.value[deleted.conversationId];
    if (list) {
      messagesByConversation.value[deleted.conversationId] = list.filter(
        (m) => m.id !== deleted.messageId
      );
    }

    const conv = conversations.value.find((c) => c.id === deleted.conversationId);
    if (!conv) return;

    if (!conv.lastMessage || conv.lastMessage.id === deleted.messageId) {
      conv.lastMessage = deleted.newLastMessage ?? null;
      conv.lastMessageAt = deleted.newLastMessage?.sentAt ?? null;
      sortConversations();
    }

    if (deleted.senderId !== authStore.currentUserId && deleted.wasUnread) {
      conv.unreadCount = Math.max(0, (conv.unreadCount || 0) - 1);
    }
  }

  async function deleteMessage(conversationId: number, messageId: number): Promise<void> {
    await apiDeleteMessage(conversationId, messageId);

    const list = messagesByConversation.value[conversationId];
    if (list) {
      messagesByConversation.value[conversationId] = list.filter((m) => m.id !== messageId);
    }

    const conv = conversations.value.find((c) => c.id === conversationId);
    if (conv && conv.lastMessage?.id === messageId) {
      const remaining = (messagesByConversation.value[conversationId] ?? []).filter(
        (m) => m.id > 0
      );
      if (remaining.length > 0) {
        const latest = remaining[remaining.length - 1];
        conv.lastMessage = latest;
        conv.lastMessageAt = latest.sentAt;
        sortConversations();
      } else if (hasMoreByConversation.value[conversationId]) {
        void loadConversations();
      } else {
        conv.lastMessage = null;
        conv.lastMessageAt = null;
        sortConversations();
      }
    }
  }

  async function refreshMessage(
    conversationId: number,
    messageId: number
  ): Promise<MessageResponse | null> {
    if (messageId <= 0) return null;

    try {
      const fresh = await apiGetMessage(conversationId, messageId);
      applyMessageUpdate(fresh);
      return fresh;
    } catch {
      return null;
    }
  }

  return {
    conversations,
    messagesByConversation,
    hasMoreByConversation,
    typingByConversation,
    activeConversationId,
    loadingInbox,
    loadingMessages,
    totalUnreadCount,
    connect,
    disconnect,
    loadConversations,
    startOrOpenConversation,
    openConversation,
    closeConversation,
    loadOlderMessages,
    refreshMessage,
    sendMessage,
    editMessage,
    deleteMessage,
    markAsRead,
    notifyTyping,
  };
});