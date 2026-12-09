import { useContext, useMemo } from "react";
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
import { ThemeContext } from "../theme/ThemeContext";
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
  color?: string;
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

function useChartColors() {
  const themeContext = useContext(ThemeContext);
  const theme = themeContext?.theme ?? "light";

  return useMemo(() => {
    if (typeof window === "undefined") {
      return {
        textPrimary: "#0f172a",
        textSecondary: "#475569",
        gridColor: "#e2e8f0",
        accent: "#2563eb",
      };
    }
    const styles = getComputedStyle(document.documentElement);
    const read = (name: string, fallback: string) =>
      styles.getPropertyValue(name).trim() || fallback;
    return {
      textPrimary: read("--text-primary", theme === "dark" ? "#f1f5f9" : "#0f172a"),
      textSecondary: read("--text-secondary", theme === "dark" ? "#cbd5e1" : "#475569"),
      gridColor: read("--border-color", theme === "dark" ? "#334155" : "#e2e8f0"),
      accent: read("--accent-color", theme === "dark" ? "#60a5fa" : "#2563eb"),
    };
  }, [theme]);
}

export function AnalyticsBarChart({
  title,
  labels,
  datasets,
  unit,
  xAxisLabel = "Period",
}: AnalyticsBarChartProps) {
  const colors = useChartColors();
  if (!hasChartData(labels, datasets)) {
    return <p className="analytics-chart__empty" role="status">No data is available for this period.</p>;
  }

  const data: ChartData<"bar", number[], string> = {
    labels,
    datasets: datasets.map((dataset) => {
      const seriesColor = dataset.color ?? colors.accent;
      return {
        label: dataset.label,
        data: dataset.values,
        backgroundColor: seriesColor,
        borderColor: seriesColor,
        borderWidth: 1,
        borderRadius: 4,
        maxBarThickness: 48,
      };
    }),
  };
  const options: ChartOptions<"bar"> = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      title: { display: true, text: title, color: colors.textPrimary },
      legend: { display: true, position: "bottom", labels: { color: colors.textSecondary } },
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
      x: {
        title: { display: true, text: xAxisLabel, color: colors.textSecondary },
        ticks: { color: colors.textSecondary },
        grid: { color: colors.gridColor },
      },
      y: {
        beginAtZero: true,
        title: { display: true, text: unit, color: colors.textSecondary },
        ticks: { color: colors.textSecondary },
        grid: { color: colors.gridColor },
      },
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
  const colors = useChartColors();
  if (!hasChartData(labels, datasets)) {
    return <p className="analytics-chart__empty" role="status">No data is available for this period.</p>;
  }

  const data: ChartData<"line", number[], string> = {
    labels,
    datasets: datasets.map((dataset) => {
      const seriesColor = dataset.color ?? colors.accent;
      return {
        label: dataset.label,
        data: dataset.values,
        borderColor: seriesColor,
        backgroundColor: seriesColor,
        borderWidth: 2,
        pointRadius: 3,
        pointHoverRadius: 5,
        tension: 0.2,
      };
    }),
  };
  const options: ChartOptions<"line"> = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      title: { display: true, text: title, color: colors.textPrimary },
      legend: { display: true, position: "bottom", labels: { color: colors.textSecondary } },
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
      x: {
        title: { display: true, text: xAxisLabel, color: colors.textSecondary },
        ticks: { color: colors.textSecondary },
        grid: { color: colors.gridColor },
      },
      y: {
        beginAtZero: true,
        title: { display: true, text: unit, color: colors.textSecondary },
        ticks: { color: colors.textSecondary },
        grid: { color: colors.gridColor },
      },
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
  colors: segmentColors,
}: AnalyticsDoughnutChartProps) {
  const colors = useChartColors();
  if (labels.length === 0 || values.length === 0) {
    return <p className="analytics-chart__empty" role="status">No data is available.</p>;
  }

  const data: ChartData<"doughnut", number[], string> = {
    labels,
    datasets: [
      {
        data: values,
        backgroundColor: segmentColors,
        borderWidth: 1,
      },
    ],
  };

  const options: ChartOptions<"doughnut"> = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      title: { display: true, text: title, color: colors.textPrimary },
      legend: { display: true, position: "bottom", labels: { color: colors.textSecondary } },
    },
  };

  return (
    <div className="analytics-chart analytics-chart--compact" role="img" aria-label={title}>
      <Doughnut data={data} options={options} />
    </div>
  );
}
