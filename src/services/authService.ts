import http, { refreshCsrfToken, setCsrfToken } from "./http";
import type {
  AuthUser,
  ForgotPasswordResponse,
  LoginResponse,
  LoginRoleParam,
  PasswordActionResponse,
  ProfileChangeRequestDto,
  ProfileDetails,
  ProfileUpdateResponse,
  UpdateProfileRequest,
  UserRole,
} from "../types/auth";

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

interface ApiLoginResponse {
  token: string;
  expiresAtUtc: string;
  role: string;
  zoneId: string | null;
  displayName: string;
}

const ROLE_TO_API: Record<UserRole, LoginRoleParam> = {
  EndUser: "end_user",
  ZoneAdmin: "zone_admin",
  Enterprise: "enterprise_admin",
};

export async function login(
  email: string,
  password: string,
  role: UserRole = "EndUser",
  rememberMe = false,
): Promise<LoginResponse> {
  const { data } = await http.post<ApiLoginResponse>("/api/auth/login", {
    email,
    password,
    role: ROLE_TO_API[role],
    rememberMe,
  });
  setCsrfToken(null);
  await refreshCsrfToken();
  const user = await getMe(data.token);
  return {
    token: "",
    expiresAt: data.expiresAtUtc,
    user,
  };
}

export async function forgotPassword(email: string): Promise<ForgotPasswordResponse> {
  const { data } = await http.post<ForgotPasswordResponse>("/api/auth/forgot-password", {
    email,
  });
  return data;
}

export async function validateResetToken(token: string): Promise<boolean> {
  try {
    await http.post("/api/auth/validate-reset-token", { token });
    return true;
  } catch {
    return false;
  }
}

export async function resetPassword(
  token: string,
  newPassword: string,
): Promise<PasswordActionResponse> {
  const { data } = await http.post<PasswordActionResponse>("/api/auth/reset-password", {
    token,
    newPassword,
  });
  return data;
}

export async function setupAccount(
  email: string,
  token: string,
  newPassword: string,
): Promise<PasswordActionResponse> {
  const { data } = await http.post<PasswordActionResponse>("/api/auth/setup-account", {
    email,
    token,
    newPassword,
  });
  return data;
}

export async function getMe(token?: string): Promise<AuthUser> {
  const { data } = await http.get<AuthUser>(
    "/api/auth/me",
    token ? { headers: { Authorization: `Bearer ${token}` } } : undefined,
  );
  return data;
}

export async function getProfile(): Promise<ProfileDetails> {
  const { data } = await http.get<ProfileDetails>("/api/profile");
  return data;
}

export async function changePassword(
  request: ChangePasswordRequest,
): Promise<PasswordActionResponse> {
  const { data } = await http.post<PasswordActionResponse>(
    "/api/settings/change-password",
    request,
  );
  return data;
}

export async function recordLogout(): Promise<void> {
  await http.post("/api/auth/logout");
  setCsrfToken(null);
}

export async function updateProfile(
  request: UpdateProfileRequest,
): Promise<ProfileUpdateResponse> {
  const { data } = await http.put<ProfileUpdateResponse>("/api/profile", request);
  return data;
}

export async function getMyProfileRequests(signal?: AbortSignal): Promise<ProfileChangeRequestDto[]> {
  const { data } = await http.get<ProfileChangeRequestDto[]>("/api/profile/requests", { signal });
  return data;
}
