import http from "../../../services/http";
import type {
	MeterDetailsDto,
	MeterListItemDto,
	MeterStatusFilter,
	MeterStatusHistoryItemDto,
} from "../types/Meter";
import type { PagedResultDto } from "../types/common";

export type ZoneMeterSortKey =
	| "meterNumber"
	| "ownerName"
	| "zoneName"
	| "status"
	| "lastReading";

export interface MeterListQuery {
	zoneId: string;
	page: number;
	pageSize: number;
	search?: string;
	status?: MeterStatusFilter;
	sortBy?: ZoneMeterSortKey;
	sortDir?: "asc" | "desc";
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
				sortBy: query.sortBy,
				sortDir: query.sortDir,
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

export async function updateMeterStatus(
	meterId: string,
	status: MeterStatusFilter,
	reason?: string,
): Promise<MeterDetailsDto> {
	const { data } = await http.patch<MeterDetailsDto>(
		`/api/meters/${encodeURIComponent(meterId)}/status`,
		{
			status,
			reason: reason?.trim() || undefined,
		},
	);
	return data;
}

export async function getMeterStatusHistory(
	meterId: string,
	signal?: AbortSignal,
): Promise<MeterStatusHistoryItemDto[]> {
	const { data } = await http.get<MeterStatusHistoryItemDto[]>(
		`/api/meters/${encodeURIComponent(meterId)}/history`,
		{ signal },
	);
	return data;
}
