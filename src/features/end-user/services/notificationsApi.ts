import { mapNotificationType } from "../../../services/enumMappers";
import {
	getNotificationsPage,
	getUnreadNotificationCount,
	markAllNotificationsRead,
	markNotificationRead,
} from "../../../services/notificationsService";
import type { EndUserNotification, NotificationFilter, NotificationsResult } from "../types/notifications";

export async function getNotifications(
	filter: NotificationFilter,
	signal?: AbortSignal,
): Promise<NotificationsResult & { unreadCount: number }> {
	const [page, unreadCount] = await Promise.all([
		getNotificationsPage(
			{
				isRead: filter === "unread" ? false : undefined,
				page: 1,
				pageSize: 50,
			},
			signal,
		),
		getUnreadNotificationCount(signal),
	]);

	const notifications: EndUserNotification[] = page.items.map((item) => {
		const type = mapNotificationType(item.type);
		return {
			id: item.id,
			type,
			title: type === "Billing" ? "Billing update" : type === "MeterAlert" ? "Meter alert" : "System notice",
			message: item.message,
			createdAt: item.createdAt,
			isRead: item.isRead,
		};
	});

	return { notifications, source: "api", unreadCount };
}

export { markNotificationRead, markAllNotificationsRead };
