import { apiClient } from '@/api/client';
import type {
  ConversationResponse,
  EditMessageRequest,
  MessageResponse,
  StartConversationRequest,
  SendMessageRequest,
} from '@/types/api';

export async function startConversation(recipientId: number): Promise<ConversationResponse> {
  const payload: StartConversationRequest = { recipientId };
  const { data } = await apiClient.post<ConversationResponse>('/conversations', payload);
  return data;
}

export async function getConversations(): Promise<ConversationResponse[]> {
  const { data } = await apiClient.get<ConversationResponse[]>('/conversations');
  return data;
}

export async function getMessages(
  conversationId: number,
  params?: { before?: number; after?: number; limit?: number }
): Promise<MessageResponse[]> {
  const { data } = await apiClient.get<MessageResponse[]>(`/conversations/${conversationId}/messages`, {
    params,
  });
  return data;
}

export async function getMessage(conversationId: number, messageId: number): Promise<MessageResponse> {
  const { data } = await apiClient.get<MessageResponse>(
    `/conversations/${conversationId}/messages/${messageId}`
  );
  return data;
}

export async function sendMessage(conversationId: number, text: string): Promise<MessageResponse> {
  const payload: SendMessageRequest = { text };
  const { data } = await apiClient.post<MessageResponse>(`/conversations/${conversationId}/messages`, payload);
  return data;
}

export async function editMessage(
  conversationId: number,
  messageId: number,
  text: string
): Promise<MessageResponse> {
  const payload: EditMessageRequest = { text };
  const { data } = await apiClient.put<MessageResponse>(
    `/conversations/${conversationId}/messages/${messageId}`,
    payload
  );
  return data;
}

export async function deleteMessage(conversationId: number, messageId: number): Promise<void> {
  await apiClient.delete(`/conversations/${conversationId}/messages/${messageId}`);
}

export async function markConversationAsRead(conversationId: number): Promise<void> {
  await apiClient.post(`/conversations/${conversationId}/read`);
}