export type NotificationFilter = "all" | "unread";
export type NotificationType = 0 | 1 | 2;

export interface NotificationDto {
	id: string;
	type: NotificationType;
	message: string;
	isRead: boolean;
	createdAt: string;
}
