import http from "../../../services/http";
import type { BulkDeactivateUsersResponse } from "../../zone/services/zoneApi";
import type { PagedQueryDto, PagedResultDto } from "../types/common";
import type {
  UserListItemDto,
  UserRoleFilter,
  UserStatusFilter,
  UserStatusSummaryDto,
} from "../types/Enterprise";

export interface UserListQuery extends PagedQueryDto {
  roles?: UserRoleFilter[];
  zoneId?: string;
  status?: UserStatusFilter;
}

export async function getUsers(
  query: UserListQuery,
  signal?: AbortSignal,
): Promise<PagedResultDto<UserListItemDto>> {
  const params = new URLSearchParams({
    page: String(query.page),
    pageSize: String(query.pageSize),
  });
  if (query.search) params.set("search", query.search);
  if (query.sortBy) params.set("sortBy", query.sortBy);
  if (query.sortDir) params.set("sortDir", query.sortDir);
  if (query.zoneId) params.set("zoneId", query.zoneId);
  if (query.status) params.set("status", query.status);
  query.roles?.forEach((role) => params.append("role", role));

  const { data } = await http.get<PagedResultDto<UserListItemDto>>(
    "/api/users",
    { params, signal },
  );
  return data;
}

export async function getUserStatusSummary(
  year: number,
  signal?: AbortSignal,
): Promise<UserStatusSummaryDto> {
  const { data } = await http.get<UserStatusSummaryDto>(
    "/api/users/status-summary",
    { params: { year }, signal },
  );
  return data;
}

export async function updateUserStatus(
  userId: string,
  status: "Active" | "Inactive",
): Promise<UserListItemDto> {
  const { data } = await http.patch<UserListItemDto>(
    `/api/users/${encodeURIComponent(userId)}/status`,
    { status },
  );
  return data;
}

export async function bulkActivateUsers(
  userIds: string[],
): Promise<BulkDeactivateUsersResponse> {
  const { data } = await http.post<BulkDeactivateUsersResponse>(
    "/api/users/bulk-activate",
    { userIds },
  );
  return data;
}

export interface CreateAdminPayload {
  name: string;
  email: string;
  phone: string;
  role: "Enterprise" | "ZoneAdmin";
  zoneId?: string | null;
  password: string;
}

export async function createAdminUser(
  payload: CreateAdminPayload,
): Promise<UserListItemDto> {
  const { data } = await http.post<UserListItemDto>("/api/users/admins", payload);
  return data;
}
