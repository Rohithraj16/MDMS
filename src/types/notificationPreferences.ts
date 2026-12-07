export type NotificationType = 0 | 1 | 2;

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
