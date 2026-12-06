export type UserRole = "EndUser" | "ZoneAdmin" | "Enterprise";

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

export type ResetTokenStatus = "valid" | "expired" | "used" | "invalid";

export interface ResetTokenValidation {
  isValid: boolean;
  status: ResetTokenStatus;
}

export interface PasswordActionResponse {
  message: string;
}

export interface UpdateProfileRequest {
  name: string;
  email: string;
  phone: string;
}

export interface ProfileDetails extends UpdateProfileRequest {
  id: string;
}
