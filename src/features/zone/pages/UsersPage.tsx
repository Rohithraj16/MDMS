import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { getErrorMessage } from "../../../services/http";
import "../../../shared/components/DataTable.css";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getCustomerDetails, getCustomers } from "../services/zoneApi";
import type { MeterStatus } from "../types/Meter";
import type { PagedResultDto } from "../types/common";
import type { CustomerDetailsDto, CustomerListItemDto } from "../types/Zone";
import "./UsersPage.css";

const PAGE_SIZE = 100;

const meterStatusLabel: Record<MeterStatus, string> = {
	0: "Active",
	1: "Inactive",
	2: "Faulty",
	3: "Retired",
};

const meterStatusTone: Record<MeterStatus, StatusBadgeTone> = {
	0: "active",
	1: "inactive",
	2: "danger",
	3: "neutral",
};

function formatLastUpdated(value: string | null): string {
	return value ? new Date(value).toLocaleString("en-IN") : "—";
}

function CustomerDetailsDialog({
	customerId,
	zoneId,
	onClose,
}: {
	customerId: string;
	zoneId: string;
	onClose: () => void;
}) {
	const [result, setResult] = useState<{
		id: string;
		data?: CustomerDetailsDto;
		error?: string;
	} | null>(null);
	const customer = result?.id === customerId ? (result.data ?? null) : null;
	const error = result?.id === customerId ? (result.error ?? null) : null;
	const isLoading = result?.id !== customerId;
	const visibleMeters = customer?.meters.filter((meter) => meter.zoneId === zoneId) ?? [];

	useEffect(() => {
		const controller = new AbortController();
		getCustomerDetails(customerId, controller.signal)
			.then((data) => {
				if (controller.signal.aborted) return;
				if (data.zoneId !== zoneId) {
					throw new Error("This customer is not in your assigned zone.");
				}
				setResult({ id: customerId, data });
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setResult({
						id: customerId,
						error: getErrorMessage(requestError),
					});
				}
			});

		return () => controller.abort();
	}, [customerId, zoneId]);

	return (
		<div
			className="zone-users__backdrop"
			onMouseDown={(event) => {
				if (event.target === event.currentTarget) onClose();
			}}
		>
			<section
				className="zone-users__dialog"
				role="dialog"
				aria-modal="true"
				aria-labelledby="customer-details-title"
			>
				<div className="zone-users__dialog-header">
					<div>
						<h2 id="customer-details-title">
							{customer ? customer.name : "Customer details"}
						</h2>
						{customer && <p>{customer.email} · {customer.zoneName ?? "—"}</p>}
					</div>
					<button
						className="zone-users__close-button"
						type="button"
						onClick={onClose}
						aria-label="Close customer details"
					>
						×
					</button>
				</div>
				{isLoading ? (
					<p className="zone-users__message" role="status">Loading customer details…</p>
				) : error ? (
					<p className="zone-users__error" role="alert">{error}</p>
				) : customer ? (
					<>
						<dl className="zone-users__summary">
							<div><dt>Customer ID</dt><dd>{customer.id}</dd></div>
							<div><dt>Phone</dt><dd>{customer.phone || "—"}</dd></div>
							<div><dt>Registered meters</dt><dd>{visibleMeters.length}</dd></div>
						</dl>
						<h3 className="zone-users__meters-heading">Customer meters</h3>
						<div className="zone-users__table-wrap">
							<table className="data-table">
								<thead>
									<tr>
										<th scope="col">Meter</th>
										<th scope="col">Status</th>
										<th scope="col">Reading (kWh)</th>
										<th scope="col">Last updated</th>
									</tr>
								</thead>
								<tbody>
									{visibleMeters.length > 0 ? (
										visibleMeters.map((meter) => (
												<tr key={meter.id}>
													<td>
														<Link to={`/zone/meters/${encodeURIComponent(meter.id)}`} onClick={onClose}>
															{meter.meterNumber}
														</Link>
													</td>
													<td>
														<StatusBadge
															label={meterStatusLabel[meter.status]}
															tone={meterStatusTone[meter.status]}
														/>
													</td>
													<td>{meter.lastReading.toLocaleString("en-IN")}</td>
													<td>{formatLastUpdated(meter.lastReadingAt)}</td>
												</tr>
											))
									) : (
										<tr><td colSpan={4}>No meters are registered in this zone.</td></tr>
									)}
								</tbody>
							</table>
						</div>
					</>
				) : null}
			</section>
		</div>
	);
}

export default function UsersPage() {
	const zoneId = useActiveZoneId();
	const [page, setPage] = useState(1);
	const [customersResult, setCustomersResult] = useState<{
		key: string;
		data?: PagedResultDto<CustomerListItemDto>;
		error?: string;
	}>({ key: "" });
	const [selectedCustomerId, setSelectedCustomerId] = useState<string | null>(null);
	const [attempt, setAttempt] = useState(0);
	const requestKey = `${zoneId ?? ""}:${page}:${attempt}`;
	const isCurrentRequest = customersResult.key === requestKey;
	const result = isCurrentRequest ? customersResult.data : undefined;
	const isLoading = Boolean(zoneId) && !isCurrentRequest;
	const visibleCustomers = result?.items.filter((customer) => customer.zoneId === zoneId) ?? [];
	const error = zoneId
		? isCurrentRequest
			? (customersResult.error ?? null)
			: null
		: "A signed-in zone-admin account is required to load customers.";

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getCustomers(zoneId, page, PAGE_SIZE, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setCustomersResult({ key: requestKey, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setCustomersResult({
						key: requestKey,
						error: getErrorMessage(requestError),
					});
				}
			});
		return () => controller.abort();
	}, [attempt, page, requestKey, zoneId]);

	return (
		<section className="zone-users">
			<PageHeader
				title="Zone User Management"
				subtitle="Customer accounts and their registered meter information."
			/>

			{isLoading ? (
				<p className="zone-users__message" role="status">Loading customers…</p>
			) : error ? (
				<div className="zone-users__error" role="alert">
					<span>{error}</span>
					{zoneId && (
						<button type="button" onClick={() => setAttempt((value) => value + 1)}>
							Try again
						</button>
					)}
				</div>
			) : (
				<>
					<div className="zone-users__table-wrap">
						<table className="data-table">
							<thead>
								<tr>
									<th scope="col">Customer</th>
									<th scope="col">Email</th>
									<th scope="col">Phone</th>
									<th scope="col">Meters</th>
									<th scope="col">Status</th>
									<th scope="col">Details</th>
								</tr>
							</thead>
							<tbody>
								{visibleCustomers.length ? (
									visibleCustomers.map((customer) => (
											<tr key={customer.id}>
												<td>{customer.name}</td>
												<td>{customer.email}</td>
												<td>{customer.phone || "—"}</td>
												<td>{customer.meterCount}</td>
												<td>{customer.status === 0 ? "Active" : "Inactive"}</td>
												<td>
													<button
														className="zone-users__details-button"
														type="button"
														onClick={() => setSelectedCustomerId(customer.id)}
													>
														View details
													</button>
												</td>
											</tr>
										))
								) : (
									<tr><td colSpan={6}>No customers found for this zone.</td></tr>
								)}
							</tbody>
						</table>
					</div>
					{result && result.totalPages > 1 && (
						<nav className="data-table__pagination" aria-label="Customer pagination">
							<span>
								Showing {(page - 1) * PAGE_SIZE + 1}-
								{Math.min(page * PAGE_SIZE, result.totalCount)} of {result.totalCount}
							</span>
							<button
								type="button"
								onClick={() => setPage((current) => current - 1)}
								disabled={page <= 1 || isLoading}
							>
								Previous
							</button>
							<span>Page {page} of {result.totalPages}</span>
							<button
								type="button"
								onClick={() => setPage((current) => current + 1)}
								disabled={page >= result.totalPages || isLoading}
							>
								Next
							</button>
						</nav>
					)}
				</>
			)}

			{selectedCustomerId !== null && zoneId && (
				<CustomerDetailsDialog
					customerId={selectedCustomerId}
					zoneId={zoneId}
					onClose={() => setSelectedCustomerId(null)}
				/>
			)}
		</section>
	);
}
