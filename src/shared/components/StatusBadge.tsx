import "./StatusBadge.css";

export type StatusBadgeTone =
  | "active"
  | "inactive"
  | "maintenance"
  | "success"
  | "warning"
  | "danger"
  | "neutral";

interface StatusBadgeProps {
  label: string;
  tone?: StatusBadgeTone;
}

export default function StatusBadge({
  label,
  tone = "neutral",
}: StatusBadgeProps) {
  return (
    <span className={`status-badge status-badge--${tone}`}>
      <span className="status-badge__dot" aria-hidden="true" />
      <span>{label}</span>
    </span>
  );
}
