import http from "../../../services/http";
import type { PagedQueryDto, PagedResultDto } from "../types/common";
import type {
  AuditLogDto,
  AuditLogStatusFilter,
} from "../types/Enterprise";

export interface AuditLogListQuery extends PagedQueryDto {
  userId?: string;
  status?: AuditLogStatusFilter;
  from?: string;
  to?: string;
}

export async function getAuditLogs(
  query: AuditLogListQuery,
  signal?: AbortSignal,
): Promise<PagedResultDto<AuditLogDto>> {
  const { data } = await http.get<PagedResultDto<AuditLogDto>>(
    "/api/audit-logs",
    { params: query, signal },
  );
  return data;
}
