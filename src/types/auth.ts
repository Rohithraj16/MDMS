export type UserRole = "EndUser" | "ZoneAdmin" | "Enterprise";

export type LoginRoleParam = "end_user" | "zone_admin" | "enterprise_admin";

export interface AuthUser {
  id: string;
  name: string;
  email: string;
  role: UserRole;
  zoneId: string | null;
}

export interface AuthSession {
  user: AuthUser;
  token: string;
  expiresAt: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  user: AuthUser;
}

export interface ForgotPasswordResponse {
  message: string;
}

export interface PasswordActionResponse {
  message: string;
}

export interface UpdateProfileRequest {
  name: string;
  email: string;
  phone: string;
  reason?: string;
}

export interface ProfileDetails {
  id: string;
  name: string;
  email: string;
  phone: string;
}

export type ProfileChangeStatus = 0 | 1 | 2;

export interface ProfileChangeRequestDto {
  id: string;
  userId: string;
  requesterName: string;
  requesterEmail: string;
  requesterRole: 0 | 1 | 2;
  zoneId: string | null;
  zoneName: string | null;
  currentName: string;
  currentEmail: string;
  currentPhone: string;
  requestedName: string;
  requestedEmail: string;
  requestedPhone: string;
  reason: string | null;
  status: ProfileChangeStatus;
  reviewedByUserId: string | null;
  reviewedByName: string | null;
  reviewerNote: string | null;
  createdAt: string;
  reviewedAt: string | null;
}

export interface ProfileUpdateResponse extends ProfileDetails {
  requiresApproval?: boolean;
  message?: string;
  pendingRequest?: ProfileChangeRequestDto | null;
}
