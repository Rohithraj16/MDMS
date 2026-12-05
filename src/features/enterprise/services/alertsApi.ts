import http from "../../../services/http";
import type { PagedQueryDto, PagedResultDto } from "../types/common";
import type {
  AlertDto,
  AlertSeverityFilter,
  AlertStatusFilter,
  AlertSummaryDto,
} from "../types/Enterprise";

export interface AlertListQuery extends PagedQueryDto {
  zoneId?: string;
  severity?: AlertSeverityFilter;
  status?: AlertStatusFilter;
}

export async function getAlerts(
  query: AlertListQuery,
  signal?: AbortSignal,
): Promise<PagedResultDto<AlertDto>> {
  const { data } = await http.get<PagedResultDto<AlertDto>>("/api/alerts", {
    params: query,
    signal,
  });
  return data;
}

export async function getAlertSummary(
  zoneId?: string,
  signal?: AbortSignal,
): Promise<AlertSummaryDto> {
  const { data } = await http.get<AlertSummaryDto>("/api/alerts/summary", {
    params: { zoneId },
    signal,
  });
  return data;
}
