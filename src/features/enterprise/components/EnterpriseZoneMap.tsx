import { useEffect, useMemo, useRef, useState } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";
import type { EnterpriseMapZoneDto } from "../services/enterpriseApi";

interface EnterpriseZoneMapProps {
	zones: EnterpriseMapZoneDto[];
	onSelectZone?: (zoneId: string) => void;
}

function buildPopupElement(zone: EnterpriseMapZoneDto, onSelectZone?: (zoneId: string) => void): HTMLElement {
	const container = document.createElement("div");
	container.className = "enterprise-map-popup";

	const title = document.createElement("strong");
	title.textContent = zone.zoneName;
	container.appendChild(title);

	const stats = [
		`Customers: ${zone.customerCount.toLocaleString("en-IN")}`,
		`Month Usage: ${zone.currentMonthConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`,
		`Critical Alerts: ${zone.criticalAlertCount}`,
	];
	for (const line of stats) {
		const row = document.createElement("div");
		row.textContent = line;
		container.appendChild(row);
	}
	for (const alert of zone.recentCriticalAlerts ?? []) {
		const detail = document.createElement("div");
		detail.textContent = `Critical: ${alert.meterNumber} · ${alert.details ?? "Meter rule threshold crossed"}`;
		container.appendChild(detail);
	}

	if (onSelectZone) {
		const action = document.createElement("button");
		action.type = "button";
		action.className = "enterprise-map-popup__btn";
		action.textContent = "View zone details";
		action.addEventListener("click", () => onSelectZone(zone.zoneId));
		container.appendChild(action);
	}

	return container;
}

export default function EnterpriseZoneMap({ zones, onSelectZone }: EnterpriseZoneMapProps) {
	const mapContainerRef = useRef<HTMLDivElement | null>(null);
	const [tileWarning, setTileWarning] = useState(false);

	const mappedZones = useMemo(
		() =>
			zones.filter(
				(z): z is EnterpriseMapZoneDto & { latitude: number; longitude: number } =>
					typeof z.latitude === "number" &&
					Number.isFinite(z.latitude) &&
					typeof z.longitude === "number" &&
					Number.isFinite(z.longitude),
			),
		[zones],
	);

	useEffect(() => {
		const el = mapContainerRef.current;
		if (!el) return;

		setTileWarning(false);
		const map = L.map(el, {
			center: [13.1, 74.8],
			zoom: 10,
			scrollWheelZoom: false,
		});

		const tileLayer = L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
			attribution: "&copy; OpenStreetMap contributors",
			maxZoom: 18,
		});
		tileLayer.on("tileerror", () => {
			setTileWarning(true);
		});
		tileLayer.addTo(map);

		if (mappedZones.length > 0) {
			const bounds = L.latLngBounds([]);
			for (const zone of mappedZones) {
				const hasCritical = zone.criticalAlertCount > 0;
				const marker = L.circleMarker([zone.latitude, zone.longitude], {
					radius: hasCritical ? 11 : 9,
					color: hasCritical ? "#b91c1c" : "#1d4ed8",
					fillColor: hasCritical ? "#ef4444" : "#3b82f6",
					fillOpacity: 0.85,
					weight: 2,
				});
				marker.bindPopup(() => buildPopupElement(zone, onSelectZone));
				marker.addTo(map);
				bounds.extend([zone.latitude, zone.longitude]);
			}

			if (mappedZones.length === 1) {
				map.setView([mappedZones[0].latitude, mappedZones[0].longitude], 11);
			} else {
				map.fitBounds(bounds, { padding: [36, 36], maxZoom: 11 });
			}
		}

		return () => {
			map.remove();
		};
	}, [mappedZones, onSelectZone]);

	return (
		<div className="enterprise-map-wrapper">
			<div className="enterprise-map-legend" aria-label="Map legend">
				<span className="enterprise-map-legend__item">
					<span className="enterprise-map-dot enterprise-map-dot--normal" />
					Operational zone
				</span>
				<span className="enterprise-map-legend__item">
					<span className="enterprise-map-dot enterprise-map-dot--critical" />
					Critical alerts active
				</span>
			</div>

			{mappedZones.length === 0 ? (
				<p className="chart-footnote">No zones have saved latitude/longitude coordinates yet.</p>
			) : (
				<div
					ref={mapContainerRef}
					className="enterprise-map-container"
					aria-label="Interactive OpenStreetMap of operational zones"
				/>
			)}

			{tileWarning && (
				<p className="enterprise-map-tile-warning" role="status">
					OpenStreetMap tiles could not be loaded; persisted zone markers and telemetry remain available below.
				</p>
			)}
		</div>
	);
}
