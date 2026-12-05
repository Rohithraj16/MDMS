import http from "../../../services/http";
import type { PagedQueryDto, PagedResultDto } from "../types/common";
import type {
  MeterListItemDto,
  MeterStatusFilter,
} from "../types/Enterprise";

export interface MeterListQuery extends PagedQueryDto {
  zoneId?: string;
  status?: MeterStatusFilter;
}

export async function getMeters(
  query: MeterListQuery,
  signal?: AbortSignal,
): Promise<PagedResultDto<MeterListItemDto>> {
  const { data } = await http.get<PagedResultDto<MeterListItemDto>>(
    "/api/meters",
    { params: query, signal },
  );
  return data;
}
