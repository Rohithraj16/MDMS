import http from "../../../services/http";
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
