import http from "../../../services/http";
import type {
	MeterDetailsDto,
	MeterListItemDto,
	MeterStatusFilter,
} from "../types/Meter";
import type { PagedResultDto } from "../types/common";

export interface MeterListQuery {
	zoneId: string;
	page: number;
	pageSize: number;
	search?: string;
	status?: MeterStatusFilter;
}

export async function getMeters(
	query: MeterListQuery,
	signal?: AbortSignal,
): Promise<PagedResultDto<MeterListItemDto>> {
	const { data } = await http.get<PagedResultDto<MeterListItemDto>>(
		"/api/meters",
		{
			params: {
				zoneId: query.zoneId,
				page: query.page,
				pageSize: query.pageSize,
				search: query.search?.trim() || undefined,
				status: query.status,
			},
			signal,
		},
	);
	return data;
}

export async function getMeterDetails(
	meterId: string,
	signal?: AbortSignal,
): Promise<MeterDetailsDto> {
	const { data } = await http.get<MeterDetailsDto>(
		`/api/meters/${encodeURIComponent(meterId)}`,
		{ signal },
	);
	return data;
}
