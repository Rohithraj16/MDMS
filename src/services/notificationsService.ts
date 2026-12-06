import http from "./http";
import { toNotificationTypeApiValue } from "./enumMappers";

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

export interface PagedResultDto<T> {
	items: T[];
	totalCount: number;
	page: number;
	pageSize: number;
	totalPages: number;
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

export async function getNotificationsPage(
	params: { isRead?: boolean; page?: number; pageSize?: number },
	signal?: AbortSignal,
): Promise<PagedResultDto<NotificationItemDto>> {
	const { data } = await http.get<PagedResultDto<NotificationItemDto>>("/api/notifications", {
		params,
		signal,
	});
	return data;
}

export async function getLatestNotifications(
	count = 5,
	signal?: AbortSignal,
): Promise<NotificationItemDto[]> {
	const { data } = await http.get<NotificationItemDto[]>("/api/notifications/latest", {
		params: { count },
		signal,
	});
	return data;
}

export async function getUnreadNotificationCount(signal?: AbortSignal): Promise<number> {
	const { data } = await http.get<number>("/api/notifications/unread-count", { signal });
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
	signal?: AbortSignal,
): Promise<NotificationPreferencesDto> {
	const { data } = await http.get<NotificationPreferencesDto>(
		"/api/settings/notification-preferences",
		{ signal },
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
