import http from "../../services/http";
import type { PagedResultDto } from "../../features/zone/types/common";

export type SupportTicketCategory = 0 | 1 | 2 | 3 | 4;
export type SupportTicketStatus = 0 | 1 | 2 | 3;

export interface SupportTicketDto {
	id: string;
	ticketNumber: string;
	userId: string;
	userName: string;
	userEmail: string;
	zoneId: string | null;
	zoneName: string | null;
	billId: string | null;
	billMonth: string | null;
	paymentId: string | null;
	paymentTransactionId: string | null;
	category: SupportTicketCategory;
	subject: string;
	description: string;
	status: SupportTicketStatus;
	resolutionNote: string | null;
	assignedToUserId: string | null;
	assignedToName: string | null;
	createdAt: string;
	updatedAt: string;
	resolvedAt: string | null;
}

export interface SupportTicketHistoryItemDto {
	id: string;
	action: string;
	details: string;
	actorName: string;
	timestamp: string;
}

export interface SupportTicketDetailsDto {
	ticket: SupportTicketDto;
	history: SupportTicketHistoryItemDto[];
}

export interface SupportTicketSummaryDto {
	openCount: number;
	inProgressCount: number;
	resolvedCount: number;
	closedCount: number;
}

export async function getSupportTickets(
	params: {
		page?: number;
		pageSize?: number;
		status?: SupportTicketStatus;
		category?: SupportTicketCategory;
		zoneId?: string;
		search?: string;
	},
	signal?: AbortSignal,
): Promise<PagedResultDto<SupportTicketDto>> {
	const { data } = await http.get<PagedResultDto<SupportTicketDto>>("/api/support-tickets", {
		params,
		signal,
	});
	return data;
}

export async function getSupportTicketSummary(
	zoneId?: string,
	signal?: AbortSignal,
): Promise<SupportTicketSummaryDto> {
	const { data } = await http.get<SupportTicketSummaryDto>("/api/support-tickets/summary", {
		params: zoneId ? { zoneId } : undefined,
		signal,
	});
	return data;
}

export async function getSupportTicketDetails(
	id: string,
	signal?: AbortSignal,
): Promise<SupportTicketDetailsDto> {
	const { data } = await http.get<SupportTicketDetailsDto>(`/api/support-tickets/${id}`, {
		signal,
	});
	return data;
}

export async function createSupportTicket(payload: {
	category: SupportTicketCategory;
	subject: string;
	description: string;
	billId?: string;
	paymentId?: string;
}): Promise<SupportTicketDetailsDto> {
	const { data } = await http.post<SupportTicketDetailsDto>("/api/support-tickets", payload);
	return data;
}

export async function addSupportTicketNote(
	id: string,
	note: string,
): Promise<SupportTicketDetailsDto> {
	const { data } = await http.post<SupportTicketDetailsDto>(`/api/support-tickets/${id}/notes`, {
		note,
	});
	return data;
}

export async function updateSupportTicketStatus(
	id: string,
	payload: {
		status: SupportTicketStatus;
		resolutionNote?: string;
		assignedToUserId?: string;
	},
): Promise<SupportTicketDetailsDto> {
	const { data } = await http.patch<SupportTicketDetailsDto>(`/api/support-tickets/${id}/status`, payload);
	return data;
}
