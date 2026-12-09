import http from "../../services/http";
import type { ProfileChangeRequestDto, ProfileChangeStatus } from "../../types/auth";
import type { PagedResultDto } from "../../features/zone/types/common";

export interface ApprovalSummaryDto {
	pendingCount: number;
	approvedCount: number;
	rejectedCount: number;
}

export async function getApprovals(
	params: {
		status?: ProfileChangeStatus;
		zoneId?: string;
		search?: string;
		page?: number;
		pageSize?: number;
		historyOnly?: boolean;
	},
	signal?: AbortSignal,
): Promise<PagedResultDto<ProfileChangeRequestDto>> {
	const { data } = await http.get<PagedResultDto<ProfileChangeRequestDto>>("/api/approvals", {
		params,
		signal,
	});
	return data;
}

export async function getApprovalSummary(
	zoneId?: string,
	signal?: AbortSignal,
): Promise<ApprovalSummaryDto> {
	const { data } = await http.get<ApprovalSummaryDto>("/api/approvals/summary", {
		params: zoneId ? { zoneId } : undefined,
		signal,
	});
	return data;
}

export async function approveProfileRequest(
	id: string,
	note?: string,
): Promise<ProfileChangeRequestDto> {
	const { data } = await http.post<ProfileChangeRequestDto>(`/api/approvals/${id}/approve`, {
		note: note?.trim() || undefined,
	});
	return data;
}

export async function rejectProfileRequest(
	id: string,
	reason: string,
): Promise<ProfileChangeRequestDto> {
	const { data } = await http.post<ProfileChangeRequestDto>(`/api/approvals/${id}/reject`, {
		reason: reason.trim(),
	});
	return data;
}
