import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { ConfirmDialog } from "../../../components/common";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import "../../../shared/components/DataTable.css";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getCustomerDetails, updateUserStatus } from "../services/zoneApi";
import AddMeterDialog from "../components/AddMeterDialog";
import type { MeterStatus } from "../types/Meter";
import type { CustomerDetailsDto } from "../types/Zone";
import "./MeterDetailsPage.css";
import "./UsersPage.css";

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

export default function CustomerDetailsPage() {
	const zoneId = useActiveZoneId();
	const { customerId } = useParams();
	const { error: toastError, success: toastSuccess } = useToast();
	const [refreshKey, setRefreshKey] = useState(0);
	const [result, setResult] = useState<{
		key: string;
		data?: CustomerDetailsDto;
		error?: string;
	}>({ key: "" });
	const [pendingTargetStatus, setPendingTargetStatus] = useState<"Active" | "Inactive" | null>(null);
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);
	const [showAddMeter, setShowAddMeter] = useState(false);

	const requestKey = `${zoneId ?? ""}:${customerId ?? ""}:${refreshKey}`;
	const customer = result.key === requestKey ? (result.data ?? null) : null;
	const error = zoneId
		? customerId
			? result.key === requestKey
				? (result.error ?? null)
				: null
			: "Customer ID is missing from this address."
		: "A signed-in zone-admin account is required to load customer details.";
	const isLoading = Boolean(zoneId && customerId) && result.key !== requestKey;
	const visibleMeters = customer?.meters.filter((meter) => meter.zoneId === zoneId) ?? [];

	useEffect(() => {
		if (!zoneId || !customerId) return;

		const controller = new AbortController();
		getCustomerDetails(customerId, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					if (data.zoneId !== zoneId) {
						throw new Error("This customer is not in your assigned zone.");
					}
					setResult({ key: requestKey, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setResult({ key: requestKey, error: getErrorMessage(requestError) });
				}
			});

		return () => controller.abort();
	}, [customerId, requestKey, zoneId]);

	async function handleConfirmStatusChange() {
		if (!customer || !pendingTargetStatus || isUpdatingStatus) return;
		setIsUpdatingStatus(true);
		try {
			await updateUserStatus(customer.id, pendingTargetStatus);
			setPendingTargetStatus(null);
			setRefreshKey((current) => current + 1);
			toastSuccess(
				`Customer "${customer.name}" marked as ${pendingTargetStatus === "Active" ? "Active" : "Inactive"}.`,
			);
		} catch (requestError: unknown) {
			toastError(getErrorMessage(requestError));
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	return (
		<section className="meter-details">
			<PageHeader
				title={customer ? customer.name : "Customer Details"}
				subtitle="Customer account status and registered zone meters."
				actions={
					<div className="zone-users__actions">
						{customer && (
							<button
								type="button"
								className="zone-users__details-button"
								disabled={isUpdatingStatus}
								onClick={() =>
									setPendingTargetStatus(customer.status === 0 ? "Inactive" : "Active")
								}
							>
								{customer.status === 0 ? "Deactivate" : "Activate"}
							</button>
						)}
						<Link className="meter-details__back-link" to="/zone/users">
							Back to users
						</Link>
					</div>
				}
			/>

			{isLoading ? (
				<p className="meter-details__message" role="status">
					Loading customer details…
				</p>
			) : error ? (
				<div className="meter-details__error" role="alert">
					<span>{error}</span>
				</div>
			) : customer ? (
				<div className="meter-details__grid">
					<section className="meter-details__card" aria-labelledby="customer-info-title">
						<h2 id="customer-info-title">Customer account</h2>
						<dl>
							<div>
								<dt>Name</dt>
								<dd>{customer.name}</dd>
							</div>
							<div>
								<dt>Email</dt>
								<dd>{customer.email}</dd>
							</div>
							<div>
								<dt>Phone</dt>
								<dd>{customer.phone || "—"}</dd>
							</div>
							<div>
								<dt>Zone</dt>
								<dd>{customer.zoneName ?? "—"}</dd>
							</div>
							<div>
								<dt>Account status</dt>
								<dd>
									<StatusBadge
										label={customer.status === 0 ? "Active" : "Inactive"}
										tone={customer.status === 0 ? "active" : "inactive"}
									/>
								</dd>
							</div>
						</dl>
					</section>

					<section className="meter-details__card" aria-labelledby="customer-meters-title">
						<div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "12px", flexWrap: "wrap", marginBottom: "12px" }}>
							<div>
								<h2 id="customer-meters-title" style={{ margin: 0 }}>
									Registered meters ({Math.max(visibleMeters.length, customer.meterCount)} of 2 meters assigned)
								</h2>
								{Math.max(visibleMeters.length, customer.meterCount) >= 2 && (
									<p className="meter-details__message" style={{ margin: "4px 0 0" }}>
										Maximum limit of 2 meters per End User reached.
									</p>
								)}
							</div>
							{zoneId && (
								<button
									type="button"
									className="zone-users__details-button"
									disabled={Math.max(visibleMeters.length, customer.meterCount) >= 2 || customer.status !== 0}
									onClick={() => setShowAddMeter(true)}
									title={
										Math.max(visibleMeters.length, customer.meterCount) >= 2
											? "Maximum of 2 meters assigned"
											: "Assign a new meter to this customer"
									}
								>
									{Math.max(visibleMeters.length, customer.meterCount) >= 2 ? "2 of 2 Assigned" : "Add Meter"}
								</button>
							)}
						</div>
						{visibleMeters.length ? (
							<div className="zone-users__table-wrap">
								<table className="data-table">
									<thead>
										<tr>
											<th scope="col">Meter Number</th>
											<th scope="col">Meter Status</th>
											<th scope="col">Reading (kWh)</th>
											<th scope="col">Last Updated</th>
										</tr>
									</thead>
									<tbody>
										{visibleMeters.map((meter) => (
											<tr key={meter.id}>
												<td>
													<Link to={`/zone/meters/${encodeURIComponent(meter.id)}`}>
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
										))}
									</tbody>
								</table>
							</div>
						) : (
							<p className="meter-details__message">No meters registered in this zone.</p>
						)}
					</section>
				</div>
			) : null}

			<ConfirmDialog
				isOpen={pendingTargetStatus !== null}
				title={
					pendingTargetStatus === "Active"
						? `Activate "${customer?.name}"?`
						: `Deactivate "${customer?.name}"?`
				}
				message={
					pendingTargetStatus === "Active"
						? `Activating ${customer?.email} restores their ability to sign in to MDMS.`
						: `Deactivating ${customer?.email} prevents them from signing in to MDMS.`
				}
				confirmText={pendingTargetStatus === "Active" ? "Activate" : "Deactivate"}
				loadingText={pendingTargetStatus === "Active" ? "Activating…" : "Deactivating…"}
				loading={isUpdatingStatus}
				onCancel={() => {
					if (!isUpdatingStatus) setPendingTargetStatus(null);
				}}
				onConfirm={() => void handleConfirmStatusChange()}
			/>

			{zoneId && customer && (
				<AddMeterDialog
					isOpen={showAddMeter}
					zoneId={zoneId}
					zoneName={customer.zoneName ?? undefined}
					fixedCustomerId={customer.id}
					onClose={() => setShowAddMeter(false)}
					onCreated={() => setRefreshKey((k) => k + 1)}
				/>
			)}
		</section>
	);
}
