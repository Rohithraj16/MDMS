import http from "./http";
import type { NotificationPreferencesDto } from "../types/notificationPreferences";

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
