import http from "./http";

export type ManagedUserRole = "EndUser" | "ZoneAdmin";

export interface CreateManagedUserRequest {
  name: string;
  email: string;
  role: ManagedUserRole;
  zoneId: string;
}

export interface CreatedManagedUser {
  id: string;
  name: string;
  email: string;
  role: number;
  zoneId: string;
}

export async function createManagedUser(request: CreateManagedUserRequest): Promise<CreatedManagedUser> {
  const { data } = await http.post<CreatedManagedUser>("/api/users", request);
  return data;
}

export async function resendUserInvite(userId: string): Promise<void> {
  await http.post(`/api/users/${encodeURIComponent(userId)}/resend-invite`);
}
