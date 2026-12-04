import http from "../../../services/http";
import type { NotificationDto } from "../types/notifications";
import type { PagedResultDto } from "../types/common";

export async function getNotifications(
	userId: string,
	isRead?: boolean,
	signal?: AbortSignal,
): Promise<PagedResultDto<NotificationDto>> {
	const { data } = await http.get<PagedResultDto<NotificationDto>>(
		"/api/notifications",
		{ params: { userId, page: 1, pageSize: 100, isRead }, signal },
	);
	return data;
}
