import { mapMeterStatus, type ApiEnum } from "../../../services/enumMappers";
import http from "../../../services/http";
import type { Meter, MeterStatus } from "../types/Meter";

interface PagedResultDto<T> {
	items: T[];
	totalCount: number;
	page: number;
	pageSize: number;
}

interface MeterListItemApiDto {
	id: string;
	meterNumber: string;
	ownerName: string;
	zoneId: string;
	zoneName: string;
	status: ApiEnum<"Active" | "Inactive" | "Faulty" | "Retired">;
	lastReading: number;
	lastReadingAt: string | null;
}

export type ZoneMeterSortKey = "meterNumber" | "ownerName" | "zoneName" | "status" | "lastReading";

export interface ZoneMetersQuery {
	page?: number;
	pageSize?: number;
	search?: string;
	status?: "all" | MeterStatus;
	sortBy?: ZoneMeterSortKey;
	sortDir?: "asc" | "desc";
}

export interface ZoneMetersPageResult {
	items: Meter[];
	totalCount: number;
	page: number;
	pageSize: number;
}

function mapStatusFilterToApi(status?: "all" | MeterStatus): string | undefined {
	if (!status || status === "all") return undefined;
	return status === "Maintenance" ? "Faulty" : status;
}

export async function getMetersPaged(
	query: ZoneMetersQuery = {},
	signal?: AbortSignal,
): Promise<ZoneMetersPageResult> {
	const page = query.page ?? 1;
	const pageSize = query.pageSize ?? 10;
	const response = await http.get<PagedResultDto<MeterListItemApiDto>>("/api/meters", {
		params: {
			page,
			pageSize,
			search: query.search?.trim() || undefined,
			status: mapStatusFilterToApi(query.status),
			sortBy: query.sortBy ?? "meterNumber",
			sortDir: query.sortDir ?? "asc",
		},
		signal,
	});

	return {
		items: response.data.items.map((item) => {
			const mapped = mapMeterStatus(item.status);
			return {
				id: item.id,
				meterNumber: item.meterNumber,
				ownerName: item.ownerName,
				zone: item.zoneName,
				status: mapped === "Faulty" || mapped === "Retired" ? "Maintenance" : mapped,
				readingKwh: item.lastReading,
				lastUpdated: item.lastReadingAt ? new Date(item.lastReadingAt).toLocaleString("en-IN") : "—",
			};
		}),
		totalCount: response.data.totalCount,
		page: response.data.page,
		pageSize: response.data.pageSize,
	};
}

export async function getMeters(signal?: AbortSignal): Promise<Meter[]> {
	const result = await getMetersPaged({ page: 1, pageSize: 100 }, signal);
	return result.items;
}
