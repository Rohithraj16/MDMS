import {
  ArcElement,
  BarElement,
  CategoryScale,
  Chart as ChartJS,
  Legend,
  LineElement,
  LinearScale,
  PointElement,
  Title,
  Tooltip,
} from "chart.js";
import type { ChartData, ChartOptions } from "chart.js";
import { Bar, Doughnut, Line } from "react-chartjs-2";
import "./AnalyticsCharts.css";

ChartJS.register(
  ArcElement,
  BarElement,
  CategoryScale,
  Legend,
  LineElement,
  LinearScale,
  PointElement,
  Title,
  Tooltip,
);

export interface AnalyticsDataset {
  label: string;
  values: number[];
  color: string;
}

interface AnalyticsBarChartProps {
  title: string;
  labels: string[];
  datasets: AnalyticsDataset[];
  unit: string;
  xAxisLabel?: string;
}

type AnalyticsLineChartProps = AnalyticsBarChartProps;

interface AnalyticsDoughnutChartProps {
  title: string;
  labels: string[];
  values: number[];
  colors: string[];
}

const numberFormatter = new Intl.NumberFormat("en-IN", {
  maximumFractionDigits: 2,
});

function formatTooltip(label: string, value: number, unit: string): string {
  return `${label}: ${numberFormatter.format(value)} ${unit}`;
}

function hasChartData(labels: string[], datasets: AnalyticsDataset[]): boolean {
  return labels.length > 0 && datasets.some((dataset) => dataset.values.length > 0);
}

export function AnalyticsBarChart({
  title,
  labels,
  datasets,
  unit,
  xAxisLabel = "Period",
}: AnalyticsBarChartProps) {
  if (!hasChartData(labels, datasets)) {
    return <p className="analytics-chart__empty" role="status">No data is available for this period.</p>;
  }

  const data: ChartData<"bar", number[], string> = {
    labels,
    datasets: datasets.map((dataset) => ({
      label: dataset.label,
      data: dataset.values,
      backgroundColor: dataset.color,
      borderColor: dataset.color,
      borderWidth: 1,
      borderRadius: 4,
      maxBarThickness: 48,
    })),
  };
  const options: ChartOptions<"bar"> = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      title: { display: true, text: title },
      legend: { display: true, position: "bottom" },
      tooltip: {
        callbacks: {
          label: (context) =>
            formatTooltip(
              context.dataset.label ?? "Value",
              Number(context.parsed.y),
              unit,
            ),
        },
      },
    },
    scales: {
      x: { title: { display: true, text: xAxisLabel } },
      y: { beginAtZero: true, title: { display: true, text: unit } },
    },
  };

  return (
    <div className="analytics-chart" role="img" aria-label={title}>
      <Bar data={data} options={options} />
    </div>
  );
}

export function AnalyticsLineChart({
  title,
  labels,
  datasets,
  unit,
  xAxisLabel = "Period",
}: AnalyticsLineChartProps) {
  if (!hasChartData(labels, datasets)) {
    return <p className="analytics-chart__empty" role="status">No data is available for this period.</p>;
  }

  const data: ChartData<"line", number[], string> = {
    labels,
    datasets: datasets.map((dataset) => ({
      label: dataset.label,
      data: dataset.values,
      borderColor: dataset.color,
      backgroundColor: dataset.color,
      borderWidth: 2,
      pointRadius: 3,
      pointHoverRadius: 5,
      tension: 0.2,
    })),
  };
  const options: ChartOptions<"line"> = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      title: { display: true, text: title },
      legend: { display: true, position: "bottom" },
      tooltip: {
        callbacks: {
          label: (context) =>
            formatTooltip(
              context.dataset.label ?? "Value",
              Number(context.parsed.y),
              unit,
            ),
        },
      },
    },
    scales: {
      x: { title: { display: true, text: xAxisLabel } },
      y: { beginAtZero: true, title: { display: true, text: unit } },
    },
  };

  return (
    <div className="analytics-chart" role="img" aria-label={title}>
      <Line data={data} options={options} />
    </div>
  );
}

export function AnalyticsDoughnutChart({
  title,
  labels,
  values,
  colors,
}: AnalyticsDoughnutChartProps) {
  if (labels.length === 0 || values.length === 0 || values.every((value) => value === 0)) {
    return <p className="analytics-chart__empty" role="status">No data is available for this period.</p>;
  }

  const data: ChartData<"doughnut", number[], string> = {
    labels,
    datasets: [
      {
        data: values,
        backgroundColor: colors,
        borderColor: "var(--surface-background, #fff)",
        borderWidth: 2,
      },
    ],
  };
  const options: ChartOptions<"doughnut"> = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      title: { display: true, text: title },
      legend: { display: true, position: "bottom" },
      tooltip: {
        callbacks: {
          label: (context) =>
            `${context.label}: ${numberFormatter.format(Number(context.parsed))}`,
        },
      },
    },
  };

  return (
    <div className="analytics-chart analytics-chart--doughnut" role="img" aria-label={title}>
      <Doughnut data={data} options={options} />
    </div>
  );
}
