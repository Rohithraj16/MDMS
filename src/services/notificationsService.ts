import http from "./http";
import type {
	NotificationDto,
	NotificationPageDto,
	NotificationPreferencesDto,
} from "../types/notifications";

export interface NotificationListQuery {
	page?: number;
	pageSize?: number;
	isRead?: boolean;
}

export async function getNotifications(
	userId: string,
	query: NotificationListQuery = {},
	signal?: AbortSignal,
): Promise<NotificationPageDto> {
	const { data } = await http.get<NotificationPageDto>("/api/notifications", {
		params: { userId, page: 1, pageSize: 100, ...query },
		signal,
	});
	return data;
}

export async function getUnreadNotificationCount(
	userId: string,
	signal?: AbortSignal,
): Promise<number> {
	const { data } = await http.get<number>("/api/notifications/unread-count", {
		params: { userId },
		signal,
	});
	return data;
}

export async function getNotificationPreferences(
	userId: string,
	signal?: AbortSignal,
): Promise<NotificationPreferencesDto> {
	const { data } = await http.get<NotificationPreferencesDto>(
		"/api/settings/notification-preferences",
		{ params: { userId }, signal },
	);
	return data;
}

export type { NotificationDto };
