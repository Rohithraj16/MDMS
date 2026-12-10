import { useEffect, useState, type FormEvent } from "react";
import { Link, useParams } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import { formatDate, formatDateTime } from "../../../services/clientPolicy";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import Modal from "../../../shared/pages/Modal";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getMeterDetails, getMeterStatusHistory, updateMeterStatus } from "../services/metersApi";
import type { MeterDetailsDto, MeterStatus, MeterStatusFilter, MeterStatusHistoryItemDto, TariffCategory } from "../types/Meter";
import "./MeterDetailsPage.css";

const statusLabels: Record<MeterStatus, string> = {
	0: "Active",
	1: "Inactive",
	2: "Faulty",
	3: "Retired",
};

const statusTones: Record<MeterStatus, StatusBadgeTone> = {
	0: "active",
	1: "inactive",
	2: "danger",
	3: "neutral",
};

const tariffLabels: Record<TariffCategory, string> = {
	0: "Residential",
	1: "Commercial",
	2: "Industrial",
	3: "Agricultural",
};

export default function MeterDetailsPage() {
	const { success: toastSuccess, error: toastError } = useToast();
	const zoneId = useActiveZoneId();
	const { meterId } = useParams();
	const [refreshKey, setRefreshKey] = useState(0);
	const requestKey = zoneId && meterId ? `${zoneId}:${meterId}:${refreshKey}` : "";
	const [detailsResult, setDetailsResult] = useState<{
		key: string;
		data?: MeterDetailsDto;
		error?: string;
	}>({ key: "" });
	const [history, setHistory] = useState<MeterStatusHistoryItemDto[]>([]);
	const [targetStatus, setTargetStatus] = useState<MeterStatusFilter | null>(null);
	const [reason, setReason] = useState("");
	const [modalError, setModalError] = useState("");
	const [isUpdating, setIsUpdating] = useState(false);

	const meter =
		requestKey && detailsResult.key === requestKey ? (detailsResult.data ?? null) : null;
	const error = zoneId === null
		? "A signed-in zone-admin account is required to load meter details."
		: requestKey && detailsResult.key === requestKey
			? (detailsResult.error ?? "")
			: "";
	const isLoading = Boolean(requestKey) && detailsResult.key !== requestKey;

	useEffect(() => {
		if (!requestKey || !meterId) return;
		const controller = new AbortController();
		getMeterDetails(meterId, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setDetailsResult({ key: requestKey, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setDetailsResult({
						key: requestKey,
						error: getErrorMessage(requestError),
					});
				}
			});
		getMeterStatusHistory(meterId, controller.signal)
			.then((items) => {
				if (!controller.signal.aborted) setHistory(items);
			})
			.catch(() => undefined);
		return () => controller.abort();
	}, [meterId, requestKey, zoneId]);

	async function handleStatusSubmit(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (!meter || !targetStatus || isUpdating) return;
		if (targetStatus !== "Active" && reason.trim().length < 3) {
			setModalError("Please provide a deactivation reason (at least 3 characters).");
			return;
		}
		setModalError("");
		setIsUpdating(true);
		try {
			await updateMeterStatus(meter.id, targetStatus, targetStatus !== "Active" ? reason.trim() : undefined);
			toastSuccess(
				targetStatus === "Active"
					? `Meter ${meter.meterNumber} activated.`
					: `Meter ${meter.meterNumber} deactivated.`,
			);
			setTargetStatus(null);
			setReason("");
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			const msg = getErrorMessage(err);
			setModalError(msg);
			toastError(msg);
		} finally {
			setIsUpdating(false);
		}
	}

	return (
		<section className="meter-details">
			<PageHeader
				title={meter ? `Meter ${meter.meterNumber}` : "Meter Details"}
				subtitle="Meter status, reading, deactivation history, and registered customer."
				actions={
					<div style={{ display: "flex", gap: 8, flexWrap: "wrap", alignItems: "center" }}>
						{meter && meter.status === 0 && (
							<button
								type="button"
								className="confirm-dialog__danger"
								onClick={() => {
									setTargetStatus("Inactive");
									setReason("");
									setModalError("");
								}}
							>
								Deactivate meter
							</button>
						)}
						{meter && meter.status !== 0 && meter.status !== 3 && (
							<button
								type="button"
								className="meter-details__back-link"
								onClick={() => {
									setTargetStatus("Active");
									setReason("");
									setModalError("");
								}}
							>
								Activate meter
							</button>
						)}
						<Link className="meter-details__back-link" to="/zone/meters">
							Back to meters
						</Link>
					</div>
				}
			/>

			{isLoading ? (
				<p className="meter-details__message" role="status">
					Loading meter details…
				</p>
			) : error ? (
				<p className="meter-details__error" role="alert">
					{error}
				</p>
			) : meter ? (
				<>
					<div className="meter-details__grid">
						<section className="meter-details__card" aria-labelledby="meter-info-title">
							<h2 id="meter-info-title">Meter information</h2>
							<dl>
								<div>
									<dt>Meter ID</dt>
									<dd>{meter.meterNumber}</dd>
								</div>
								<div>
									<dt>Status</dt>
									<dd>
										<StatusBadge
											label={statusLabels[meter.status]}
											tone={statusTones[meter.status]}
										/>
									</dd>
								</div>
								{meter.deactivatedReason && (
									<div>
										<dt>Deactivation reason</dt>
										<dd>{meter.deactivatedReason}</dd>
									</div>
								)}
								{meter.deactivatedAt && (
									<div>
										<dt>Deactivated at</dt>
										<dd>{formatDateTime(meter.deactivatedAt)}</dd>
									</div>
								)}
								<div>
									<dt>Zone</dt>
									<dd>{meter.zoneName}</dd>
								</div>
								<div>
									<dt>Current reading</dt>
									<dd>{meter.lastReading.toLocaleString("en-IN")} kWh</dd>
								</div>
								<div>
									<dt>Last updated</dt>
									<dd>{meter.lastReadingAt ? formatDateTime(meter.lastReadingAt) : "—"}</dd>
								</div>
								<div>
									<dt>Installed</dt>
									<dd>{formatDate(meter.installedDate)}</dd>
								</div>
								<div>
									<dt>Address</dt>
									<dd>{meter.address ?? "—"}</dd>
								</div>
							</dl>
						</section>

						<section
							className="meter-details__card"
							aria-labelledby="meter-customer-title"
						>
							<h2 id="meter-customer-title">Registered customer</h2>
							<dl>
								<div>
									<dt>Customer</dt>
									<dd>{meter.ownerName}</dd>
								</div>
								<div>
									<dt>Tariff category</dt>
									<dd>{tariffLabels[meter.tariffCategory] ?? meter.tariffCategory}</dd>
								</div>
							</dl>
							<Link className="meter-details__customers-link" to="/zone/users">
								View customer directory
							</Link>
						</section>
					</div>

					<section className="meter-details__card" style={{ marginTop: 16 }} aria-label="Meter status history">
						<h2>Status & audit history</h2>
						{history.length === 0 ? (
							<p>No status audit events recorded for this meter yet.</p>
						) : (
							<ul style={{ margin: 0, paddingLeft: 18, display: "grid", gap: 6 }}>
								{history.map((item) => (
									<li key={item.id}>
										<strong>{item.action}</strong> by {item.actorName} · {formatDateTime(item.timestamp)}
										<div><small>{item.details}</small></div>
									</li>
								))}
							</ul>
						)}
					</section>
				</>
			) : (
				<p className="meter-details__error" role="alert">
					Meter ID is missing from this address.
				</p>
			)}

			<Modal
				isOpen={Boolean(targetStatus)}
				onClose={() => !isUpdating && setTargetStatus(null)}
				title={targetStatus === "Active" ? "Activate Meter" : "Deactivate Meter"}
			>
				<form onSubmit={(e) => void handleStatusSubmit(e)} style={{ display: "grid", gap: 12 }}>
					<p style={{ margin: 0 }}>
						{targetStatus === "Active"
							? `Activate meter ${meter?.meterNumber}?`
							: `Deactivating meter ${meter?.meterNumber} prevents billing and reading ingestion while inactive.`}
					</p>
					{targetStatus !== "Active" && (
						<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
							<span>Deactivation reason (required)</span>
							<textarea
								required
								minLength={3}
								maxLength={500}
								value={reason}
								onChange={(e) => setReason(e.target.value)}
								placeholder="Reason for deactivating this meter..."
								style={{ minHeight: 84, padding: 8, borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
							/>
						</label>
					)}
					{modalError && <p role="alert" style={{ margin: 0, color: "var(--danger-text)" }}>{modalError}</p>}
					<div className="modal__footer">
						<button type="button" onClick={() => setTargetStatus(null)} disabled={isUpdating}>Cancel</button>
						<button
							type="submit"
							disabled={isUpdating}
							className={targetStatus === "Active" ? "meter-details__back-link" : "confirm-dialog__danger"}
						>
							{isUpdating ? "Saving…" : targetStatus === "Active" ? "Confirm Activate" : "Confirm Deactivate"}
						</button>
					</div>
				</form>
			</Modal>
		</section>
	);
}
