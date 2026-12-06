import http from "./http";
import { toNotificationTypeApiValue } from "./enumMappers";
import type {
	NotificationDto,
	NotificationPageDto,
	NotificationPreferencesDto as SharedNotificationPreferencesDto,
} from "../types/notifications";

export const NOTIFICATIONS_CHANGED_EVENT = "mdms:notifications-changed";

export function notifyNotificationsChanged(): void {
	if (typeof window !== "undefined") {
		window.dispatchEvent(new Event(NOTIFICATIONS_CHANGED_EVENT));
	}
}

export type NotificationTypeName = "Billing" | "MeterAlert" | "System";

export interface NotificationItemDto {
	id: string;
	type: NotificationTypeName | number;
	message: string;
	isRead: boolean;
	createdAt: string;
}

export interface NotificationTypePreferenceDto {
	type: NotificationTypeName | number;
	isEnabled: boolean;
}

export interface NotificationPreferencesDto {
	userId: string;
	preferences: NotificationTypePreferenceDto[];
	emailEnabled: boolean;
	smsEnabled: boolean;
}

export interface UpdateNotificationPreferencesPayload {
	emailEnabled: boolean;
	smsEnabled: boolean;
	preferences?: NotificationTypePreferenceDto[];
}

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

export async function getLatestNotifications(
	userId?: string,
	count = 5,
	signal?: AbortSignal,
): Promise<NotificationItemDto[]> {
	const { data } = await http.get<NotificationItemDto[]>("/api/notifications/latest", {
		params: userId ? { userId, count } : { count },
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

export async function markNotificationRead(id: string): Promise<NotificationItemDto> {
	const { data } = await http.post<NotificationItemDto>(`/api/notifications/${encodeURIComponent(id)}/read`);
	notifyNotificationsChanged();
	return data;
}

export async function markAllNotificationsRead(): Promise<number> {
	const { data } = await http.post<{ markedCount: number }>("/api/notifications/read-all");
	notifyNotificationsChanged();
	return data.markedCount;
}

export async function getNotificationPreferences(
	userId: string,
	signal?: AbortSignal,
): Promise<SharedNotificationPreferencesDto> {
	const { data } = await http.get<SharedNotificationPreferencesDto>(
		"/api/settings/notification-preferences",
		{ params: { userId }, signal },
	);
	return data;
}

export async function updateNotificationPreferences(
	payload: UpdateNotificationPreferencesPayload,
): Promise<NotificationPreferencesDto> {
	const { data } = await http.put<NotificationPreferencesDto>(
		"/api/settings/notification-preferences",
		{
			emailEnabled: payload.emailEnabled,
			smsEnabled: payload.smsEnabled,
			preferences: payload.preferences?.map((pref) => ({
				type: toNotificationTypeApiValue(pref.type),
				isEnabled: pref.isEnabled,
			})),
		},
	);
	return data;
}

export type { NotificationDto };
