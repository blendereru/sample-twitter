import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from '@microsoft/signalr';
import type {
  NotificationRemovedDto,
  NotificationResponse,
  NotificationsReadDto,
} from '@/types/api';

type NotificationReceivedHandler = (notification: NotificationResponse) => void;
type NotificationRemovedHandler = (removed: NotificationRemovedDto) => void;
type NotificationsReadHandler = (read: NotificationsReadDto) => void;
type ReconnectedHandler = () => void;

class NotificationConnectionManager {
  private connection: HubConnection | null = null;
  private startPromise: Promise<void> | null = null;

  private receivedHandlers = new Set<NotificationReceivedHandler>();
  private removedHandlers = new Set<NotificationRemovedHandler>();
  private readHandlers = new Set<NotificationsReadHandler>();
  private reconnectedHandlers = new Set<ReconnectedHandler>();

  private ensureConnection(): HubConnection {
    if (this.connection) {
      return this.connection;
    }

    const conn = new HubConnectionBuilder()
      .withUrl('/hubs/notifications', { withCredentials: true })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    conn.on('NotificationReceived', (notification: NotificationResponse) => {
      for (const handler of this.receivedHandlers) {
        handler(notification);
      }
    });

    conn.on('NotificationRemoved', (removed: NotificationRemovedDto) => {
      for (const handler of this.removedHandlers) {
        handler(removed);
      }
    });

    conn.on('NotificationsRead', (read: NotificationsReadDto) => {
      for (const handler of this.readHandlers) {
        handler(read);
      }
    });

    conn.onreconnected(() => {
      for (const handler of this.reconnectedHandlers) {
        handler();
      }
    });

    this.connection = conn;
    return conn;
  }

  async start(): Promise<void> {
    const conn = this.ensureConnection();
    if (conn.state === HubConnectionState.Connected) {
      return;
    }
    if (this.startPromise) {
      return this.startPromise;
    }

    this.startPromise = conn
      .start()
      .catch((err) => {
        console.warn('Notifications SignalR connection failed to start:', err);
      })
      .finally(() => {
        this.startPromise = null;
      });

    return this.startPromise;
  }

  async stop(): Promise<void> {
    if (!this.connection) {
      return;
    }
    const conn = this.connection;
    this.connection = null;
    this.startPromise = null;
    if (conn.state !== HubConnectionState.Disconnected) {
      try {
        await conn.stop();
      } catch {
        // Ignore stop errors during logout/cleanup.
      }
    }
  }

  onNotificationReceived(handler: NotificationReceivedHandler): () => void {
    this.receivedHandlers.add(handler);
    return () => this.receivedHandlers.delete(handler);
  }

  onNotificationRemoved(handler: NotificationRemovedHandler): () => void {
    this.removedHandlers.add(handler);
    return () => this.removedHandlers.delete(handler);
  }

  onNotificationsRead(handler: NotificationsReadHandler): () => void {
    this.readHandlers.add(handler);
    return () => this.readHandlers.delete(handler);
  }

  onReconnected(handler: ReconnectedHandler): () => void {
    this.reconnectedHandlers.add(handler);
    return () => this.reconnectedHandlers.delete(handler);
  }
}

export const notificationConnection = new NotificationConnectionManager();