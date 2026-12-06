import http from "../../../services/http";
import type { PagedQueryDto, PagedResultDto } from "../types/common";
import type {
  ZoneDto,
  ZoneStatusFilter,
} from "../types/Enterprise";

export interface ZoneListQuery extends PagedQueryDto {
  status?: ZoneStatusFilter;
}

export async function getZones(
  query: ZoneListQuery,
  signal?: AbortSignal,
): Promise<PagedResultDto<ZoneDto>> {
  const { data } = await http.get<PagedResultDto<ZoneDto>>("/api/zones", {
    params: query,
    signal,
  });
  return data;
}

export async function getZone(
  zoneId: string,
  signal?: AbortSignal,
): Promise<ZoneDto> {
  const { data } = await http.get<ZoneDto>(
    `/api/zones/${encodeURIComponent(zoneId)}`,
    { signal },
  );
  return data;
}
