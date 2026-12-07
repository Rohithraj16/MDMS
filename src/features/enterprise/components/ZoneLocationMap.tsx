import { useEffect, useRef, useState } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";
import { hasValidZoneCoordinates } from "../services/enterpriseApi";

interface ZoneLocationMapProps {
	latitude: number | null;
	longitude: number | null;
	interactive?: boolean;
	height?: number;
	label?: string;
	onSelectCoordinates?: (latitude: number, longitude: number) => void;
}

const DEFAULT_CENTER: L.LatLngTuple = [13.0, 74.85];
const DEFAULT_ZOOM = 9;
const FOCUSED_ZOOM = 12;

function normalizeLongitude(lng: number): number {
	const wrapped = ((((lng + 180) % 360) + 360) % 360) - 180;
	return Number(wrapped.toFixed(6));
}

/**
 * Interactive Leaflet coordinate picker and read-only zone location preview.
 */
export default function ZoneLocationMap({
	latitude,
	longitude,
	interactive = false,
	height = 240,
	label,
	onSelectCoordinates,
}: ZoneLocationMapProps) {
	const containerRef = useRef<HTMLDivElement | null>(null);
	const mapRef = useRef<L.Map | null>(null);
	const markerRef = useRef<L.CircleMarker | null>(null);
	const onSelectRef = useRef(onSelectCoordinates);
	const [tileWarning, setTileWarning] = useState(false);

	useEffect(() => {
		onSelectRef.current = onSelectCoordinates;
	}, [onSelectCoordinates]);

	const hasCoords = hasValidZoneCoordinates(latitude, longitude);

	useEffect(() => {
		const el = containerRef.current;
		if (!el) return;

		const initialCenter: L.LatLngTuple = hasCoords
			? [latitude as number, longitude as number]
			: DEFAULT_CENTER;
		const initialZoom = hasCoords ? FOCUSED_ZOOM : DEFAULT_ZOOM;

		const map = L.map(el, {
			center: initialCenter,
			zoom: initialZoom,
			scrollWheelZoom: interactive,
		});
		mapRef.current = map;

		const tileLayer = L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
			attribution: "&copy; OpenStreetMap contributors",
			maxZoom: 18,
		});
		tileLayer.on("tileerror", () => {
			setTileWarning(true);
		});
		tileLayer.addTo(map);

		const handleClick = (event: L.LeafletMouseEvent) => {
			if (!interactive) return;
			const nextLat = Number(Math.max(-90, Math.min(90, event.latlng.lat)).toFixed(6));
			const nextLng = normalizeLongitude(event.latlng.lng);
			onSelectRef.current?.(nextLat, nextLng);
		};

		if (interactive) {
			map.on("click", handleClick);
		}

		const rafId = requestAnimationFrame(() => map.invalidateSize());
		const timerId = window.setTimeout(() => map.invalidateSize(), 280);

		return () => {
			cancelAnimationFrame(rafId);
			window.clearTimeout(timerId);
			if (interactive) {
				map.off("click", handleClick);
			}
			markerRef.current = null;
			mapRef.current = null;
			map.remove();
		};
		// Re-initialize only when interactive mode changes; coordinate updates flow through the effect below.
		// eslint-disable-next-line react-hooks/exhaustive-deps
	}, [interactive]);

	useEffect(() => {
		const map = mapRef.current;
		if (!map) return;

		if (!hasCoords) {
			if (markerRef.current) {
				markerRef.current.remove();
				markerRef.current = null;
			}
			return;
		}

		const latLng: L.LatLngTuple = [latitude as number, longitude as number];
		if (!markerRef.current) {
			markerRef.current = L.circleMarker(latLng, {
				radius: 9,
				color: "#1d4ed8",
				fillColor: "#3b82f6",
				fillOpacity: 0.9,
				weight: 2.5,
			}).addTo(map);
		} else {
			markerRef.current.setLatLng(latLng);
		}

		const tooltipText = label
			? `${label} (${(latitude as number).toFixed(4)}, ${(longitude as number).toFixed(4)})`
			: `${(latitude as number).toFixed(4)}, ${(longitude as number).toFixed(4)}`;
		markerRef.current.bindTooltip(tooltipText, { direction: "top", offset: [0, -6] });

		const currentZoom = map.getZoom();
		map.setView(latLng, Math.max(currentZoom, FOCUSED_ZOOM), { animate: false });
	}, [hasCoords, label, latitude, longitude]);

	return (
		<div className="zone-location-map">
			<div
				ref={containerRef}
				className={`zone-location-map__canvas${interactive ? " zone-location-map__canvas--interactive" : ""}`}
				style={{ height: `${height}px` }}
				aria-label={
					interactive
						? "Interactive OpenStreetMap for selecting zone latitude and longitude"
						: "Map preview of saved zone coordinates"
				}
			/>
			{tileWarning && (
				<p className="zone-location-map__warning" role="status">
					Map tiles could not be loaded right now; manual latitude and longitude values still apply.
				</p>
			)}
		</div>
	);
}
