import type { ConsumptionPointDto } from "../types/dashboard";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";

interface ConsumptionChartProps {
	points: ConsumptionPointDto[];
}

export default function ConsumptionChart({ points }: ConsumptionChartProps) {
	return (
		<AnalyticsBarChart
			title="Consumption by period"
			labels={points.map((point) => point.label)}
			datasets={[
				{
					label: "Consumption",
					values: points.map((point) => point.valueKwh),
					color: "#2563eb",
				},
			]}
			unit="kWh"
		/>
	);
}
