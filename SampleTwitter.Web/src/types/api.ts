export interface SignUpRequest {
  email: string;
  password: string;
  /** Optional; a random username is assigned when omitted. */
  username?: string | null;
}

export interface SignUpResponse {
  userId: number;
  message: string;
}

export interface ConfirmEmailResponse {
  message: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  userId: number;
  email: string;
  message: string;
}

export interface MeResponse {
  id: number;
  email: string;
  registeredAt: string;
  username: string;
  imageUrl?: string | null;
  updatedAt?: string | null;
}

export interface UserResponse {
  id: number;
  email: string;
  registeredAt: string;
  username: string;
  imageUrl?: string | null;
  updatedAt?: string | null;
  followersCount?: number;
  followingCount?: number;
  isFollowing?: boolean;
}

export interface FollowResponse {
  followerId: number;
  followingId: number;
  createdAt: string;
}

export interface EditProfileRequest {
  username: string;
  imageUrl?: string | null;
}

export interface EditProfileResponse {
  id: number;
  username: string;
  imageUrl?: string | null;
  updatedAt?: string | null;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface ChangePasswordResponse {
  message: string;
}

export interface ChangeEmailRequest {
  newEmail: string;
  currentPassword: string;
}

export interface ChangeEmailResponse {
  userId: number;
  email: string;
  message: string;
}

export interface ForgotPasswordRequest {
  email: string;
}

export interface ForgotPasswordResponse {
  message: string;
}

export interface ResetPasswordRequest {
  userId: number;
  token: string;
  newPassword: string;
}

export interface ResetPasswordResponse {
  message: string;
}

export interface CreatePostRequest {
  text?: string;
  imageUrl?: string;
  replyId?: number;
  quoteId?: number;
}

export interface CreatePostResponse {
  postId: number;
  message: string;
}

export interface EditPostRequest {
  text?: string;
  imageUrl?: string;
}

export interface EditPostResponse {
  id: number;
  text?: string;
  imageUrl?: string;
  updatedAt?: string;
}

export interface RepostResponse {
  postId: number;
  userId: number;
  createdAt: string;
}

export interface BookmarkResponse {
  postId: number;
  userId: number;
  createdAt: string;
}

export interface PostAuthorDto {
  id: number;
  username: string;
}

export interface QuotedPostDto {
  id: number;
  text?: string;
  imageUrl?: string;
  createdAt: string;
  updatedAt?: string;
  author: PostAuthorDto;
}

export interface PostFeedItemDto {
  id: number;
  text?: string;
  imageUrl?: string;
  createdAt: string;
  updatedAt?: string;
  repostCount: number;
  replyCount: number;
  isBookmarked?: boolean;
  isReposted?: boolean;
  quoteId?: number | null;
  quotedPost?: QuotedPostDto | null;
}

export interface PostFeedResponse {
  items: PostFeedItemDto[];
  author: PostAuthorDto;
}

export interface PostResponse {
  id: number;
  text?: string;
  imageUrl?: string;
  createdAt: string;
  updatedAt?: string;
  author: PostAuthorDto;
  replyId?: number | null;
  repostCount: number;
  replyCount: number;
  isBookmarked?: boolean;
  isReposted?: boolean;
  replyToAuthor?: PostAuthorDto | null;
  quoteId?: number | null;
  quotedPost?: QuotedPostDto | null;
}

export interface ReplyFeedItemDto {
  id: number;
  text?: string;
  imageUrl?: string;
  createdAt: string;
  updatedAt?: string;
  parentPost?: PostResponse | null;
  repostCount: number;
  replyCount: number;
  isBookmarked?: boolean;
  isReposted?: boolean;
  quoteId?: number | null;
  quotedPost?: QuotedPostDto | null;
}

export interface ReplyFeedResponse {
  items: ReplyFeedItemDto[];
  author: PostAuthorDto;
}


export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  requestId?: string;
  traceId?: string;
  timestamp?: string;
  errors?: Record<string, string[]>;
}

export interface ApiError {
  message: string;
  status?: number;
  title?: string;
  detail?: string;
  fieldErrors?: Record<string, string[]>;
}


export interface UploadImageResponse {
  url: string;
}


export interface ResendConfirmationEmailRequest {
  email: string;
}

export interface ResendConfirmationEmailResponse {
  message: string;
}


export interface SignOutResponse {
  message: string;
}


export interface ConversationParticipantDto {
  id: number;
  username: string;
  imageUrl?: string | null;
}

export interface MessageResponse {
  id: number;
  conversationId: number;
  senderId: number;
  senderUsername: string;
  text: string;
  sentAt: string;
  readAt?: string | null;
  editedAt?: string | null;
  pending?: boolean;
}

export interface ConversationResponse {
  id: number;
  otherParticipant: ConversationParticipantDto;
  createdAt: string;
  lastMessageAt?: string | null;
  lastMessage?: MessageResponse | null;
  unreadCount: number;
}

export interface StartConversationRequest {
  recipientId: number;
}

export interface SendMessageRequest {
  text: string;
}

export interface EditMessageRequest {
  text: string;
}

export interface ConversationReadDto {
  conversationId: number;
  readerId: number;
  readAt: string;
}

export interface MessageDeletedDto {
  conversationId: number;
  messageId: number;
  senderId: number;
  wasUnread: boolean;
  newLastMessage?: MessageResponse | null;
}

export interface TypingDto {
  conversationId: number;
  userId: number;
}

export type NotificationType = 'Reply' | 'Quote' | 'Repost';

export interface NotificationActorDto {
  id: number;
  username: string;
  imageUrl?: string | null;
}

export interface NotificationPostSnippetDto {
  id: number;
  text?: string | null;
  imageUrl?: string | null;
}

export interface NotificationResponse {
  id: number;
  type: NotificationType;
  actor: NotificationActorDto;
  targetPost: NotificationPostSnippetDto;
  sourcePost?: NotificationPostSnippetDto | null;
  createdAt: string;
  readAt?: string | null;
}

export interface NotificationUnreadCountResponse {
  unreadCount: number;
}

export interface NotificationRemovedDto {
  notificationId: number;
  wasUnread: boolean;
}

export interface NotificationsReadDto {
  notificationId?: number | null;
  readAt: string;
}