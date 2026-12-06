export type NotificationFilter = "all" | "unread";
export type NotificationType = 0 | 1 | 2;

export interface NotificationDto {
	id: string;
	type: NotificationType;
	message: string;
	isRead: boolean;
	createdAt: string;
}

export interface NotificationPageDto {
	items: NotificationDto[];
	totalCount: number;
	page: number;
	pageSize: number;
	totalPages: number;
}

export interface NotificationTypePreferenceDto {
	type: NotificationType;
	isEnabled: boolean;
}

export interface NotificationPreferencesDto {
	userId: string;
	emailEnabled?: boolean;
	smsEnabled?: boolean;
	preferences: NotificationTypePreferenceDto[];
}
