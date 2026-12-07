import http from "./http";
import type {
  AuthUser,
  ForgotPasswordResponse,
  LoginResponse,
  LoginRole,
  PasswordActionResponse,
  ProfileDetails,
  UpdateProfileRequest,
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

export async function login(email: string, password: string, role: LoginRole, rememberMe: boolean): Promise<LoginResponse> {
  const { data } = await http.post<ApiLoginResponse>("/api/auth/login", { email, password, role, rememberMe });
  const user = await getMe(data.token);
  return {
    token: data.token,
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

export async function getMe(token: string): Promise<AuthUser> {
  const { data } = await http.get<AuthUser>("/api/auth/me", {
    headers: { Authorization: `Bearer ${token}` },
  });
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

export async function updateProfile(
  request: UpdateProfileRequest,
): Promise<ProfileDetails> {
  const { data } = await http.put<ProfileDetails>("/api/profile", request);
  return data;
}
