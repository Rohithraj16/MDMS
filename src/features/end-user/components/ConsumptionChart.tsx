import type { ConsumptionPointDto } from "../types/dashboard";

interface ConsumptionChartProps {
	points: ConsumptionPointDto[];
}

export default function ConsumptionChart({ points }: ConsumptionChartProps) {
	if (points.length === 0) {
		return <p className="chart-empty">No consumption data for this period.</p>;
	}

	const max = Math.max(...points.map((point) => point.valueKwh), 1);

	return (
		<div
			className="chart"
			role="img"
			aria-label="Bar chart of energy consumption in kWh"
		>
			{points.map((point) => (
				<div key={point.label} className="chart__col">
					<span className="chart__value">{point.valueKwh}</span>
					<div
						className="chart__bar"
						style={{ height: `${(point.valueKwh / max) * 100}%` }}
						title={`${point.label}: ${point.valueKwh} kWh`}
					/>
					<span className="chart__label">{point.label}</span>
				</div>
			))}
		</div>
	);
}
