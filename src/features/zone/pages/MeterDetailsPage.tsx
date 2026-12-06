import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, {
	type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import { getMeterDetails } from "../services/metersApi";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import type { MeterDetailsDto, MeterStatus, TariffCategory } from "../types/Meter";
import "./MeterDetailsPage.css";

const statusTones: Record<MeterStatus, StatusBadgeTone> = {
	0: "active",
	1: "inactive",
	2: "danger",
	3: "neutral",
};

const statusLabels: Record<MeterStatus, string> = {
	0: "Active",
	1: "Inactive",
	2: "Faulty",
	3: "Retired",
};

const tariffLabels: Record<TariffCategory, string> = {
	0: "Residential",
	1: "Commercial",
	2: "Industrial",
	3: "Agricultural",
};

export default function MeterDetailsPage() {
	const zoneId = useActiveZoneId();
	const { meterId } = useParams();
	const [result, setResult] = useState<{
		key: string;
		data?: MeterDetailsDto;
		error?: string;
	}>({ key: "" });
	const requestKey = `${zoneId ?? ""}:${meterId ?? ""}`;
	const meter = result.key === requestKey ? (result.data ?? null) : null;
	const error = zoneId
		? result.key === requestKey
			? (result.error ?? null)
			: null
		: "A signed-in zone-admin account is required to load meter details.";
	const isLoading = Boolean(zoneId && meterId) && result.key !== requestKey;

	useEffect(() => {
		if (!zoneId || !meterId) {
			return;
		}

		const controller = new AbortController();
		getMeterDetails(meterId, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					if (data.zoneId !== zoneId) {
						throw new Error("This meter is not in your assigned zone.");
					}
					setResult({ key: requestKey, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setResult({
						key: requestKey,
						error: getErrorMessage(requestError),
					});
				}
			});

		return () => controller.abort();
	}, [meterId, requestKey, zoneId]);

	return (
		<section className="meter-details">
			<PageHeader
				title={meter ? `Meter ${meter.meterNumber}` : "Meter Details"}
				subtitle="Meter status, reading, and registered customer."
				actions={
					<Link className="meter-details__back-link" to="/zone/meters">
						Back to meters
					</Link>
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
							<dd>{meter.lastReadingAt ? new Date(meter.lastReadingAt).toLocaleString("en-IN") : "—"}</dd>
							</div>
						<div><dt>Installed</dt><dd>{new Date(meter.installedDate).toLocaleDateString("en-IN")}</dd></div>
						<div><dt>Address</dt><dd>{meter.address ?? "—"}</dd></div>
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
							<div><dt>Tariff category</dt><dd>{tariffLabels[meter.tariffCategory] ?? meter.tariffCategory}</dd></div>
						</dl>
						<Link className="meter-details__customers-link" to="/zone/users">
							View customer directory
						</Link>
					</section>
				</div>
			) : (
				<p className="meter-details__error" role="alert">
					Meter ID is missing from this address.
				</p>
			)}
		</section>
	);
}
