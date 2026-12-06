import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import "../../../shared/components/DataTable.css";
import AddMeterDialog from "../components/AddMeterDialog";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getMeters } from "../services/metersApi";
import type {
  MeterListItemDto,
  MeterStatus,
  MeterStatusFilter,
} from "../types/Meter";
import type { PagedResultDto } from "../types/common";
import "./MetersPage.css";

const PAGE_SIZE = 10;

type MeterFilter = "all" | MeterStatusFilter;

const statusTones: Record<MeterStatus, StatusBadgeTone> = {
  0: "active",
  1: "inactive",
  2: "danger",
  3: "neutral",
};

const statusLabels: Record<MeterStatus, MeterStatusFilter> = {
  0: "Active",
  1: "Inactive",
  2: "Faulty",
  3: "Retired",
};

const meterTabs: TabItem<MeterFilter>[] = [
  { value: "all", label: "All meters" },
  { value: "Active", label: "Active" },
  { value: "Inactive", label: "Inactive" },
  { value: "Faulty", label: "Faulty" },
  { value: "Retired", label: "Retired" },
];

function formatLastUpdated(value: string | null): string {
  return value
    ? new Date(value).toLocaleString("en-IN")
    : "—";
}

export default function MetersPage() {
  const zoneId = useActiveZoneId();
  const [filter, setFilter] = useState<MeterFilter>("all");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [metersResult, setMetersResult] = useState<{
    key: string;
    data?: PagedResultDto<MeterListItemDto>;
    error?: string;
  }>({ key: "" });
  const [attempt, setAttempt] = useState(0);
  const [isAddMeterOpen, setIsAddMeterOpen] = useState(false);
  const requestKey = `${zoneId ?? ""}:${filter}:${search}:${page}:${attempt}`;
  const isCurrentRequest = metersResult.key === requestKey;
  const result = isCurrentRequest ? metersResult.data : undefined;
  const isLoading = Boolean(zoneId) && !isCurrentRequest;
  const loadError = zoneId
    ? isCurrentRequest
      ? (metersResult.error ?? null)
      : null
    : "A signed-in zone-admin account is required to load meters.";

  useEffect(() => {
    if (!zoneId) {
      return;
    }

    const controller = new AbortController();

    getMeters({
      zoneId,
      page,
      pageSize: PAGE_SIZE,
      search,
      status: filter === "all" ? undefined : filter,
    }, controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) {
          setMetersResult({ key: requestKey, data });
        }
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) {
          setMetersResult({
            key: requestKey,
            error: getErrorMessage(error),
          });
        }
      });

    return () => controller.abort();
  }, [filter, page, requestKey, search, zoneId]);

  return (
    <section>
      <PageHeader
        title="Zone Meter Management"
        subtitle="Meters loaded from the MDMS API."
        actions={
          <button
            className="zone-meters__add-button"
            type="button"
            onClick={() => setIsAddMeterOpen(true)}
            disabled={!zoneId}
          >
            Add Meter
          </button>
        }
      />
      <Tabs
        items={meterTabs}
        value={filter}
        onChange={(value) => {
          setFilter(value);
          setPage(1);
        }}
        ariaLabel="Filter meters by status"
      />
      <label className="zone-meters__search">
        <span>Search meters or customers</span>
        <input
          type="search"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
          placeholder="Search..."
        />
      </label>
      {isLoading ? (
        <p role="status">Loading meters...</p>
      ) : loadError ? (
        <div role="alert">
          <span>{loadError}</span>
          {zoneId && (
            <button type="button" onClick={() => setAttempt((value) => value + 1)}>
              Try again
            </button>
          )}
        </div>
      ) : (
        <>
          <div className="zone-meters__table-wrap">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Meter</th>
                  <th scope="col">Customer</th>
                  <th scope="col">Zone</th>
                  <th scope="col">Status</th>
                  <th scope="col">Reading (kWh)</th>
                  <th scope="col">Last updated</th>
                </tr>
              </thead>
              <tbody>
                {result?.items.length ? (
                  result.items.map((meter) => (
                    <tr key={meter.id}>
                      <td>
                        <Link to={`/zone/meters/${encodeURIComponent(meter.id)}`}>
                          {meter.meterNumber}
                        </Link>
                      </td>
                      <td>{meter.ownerName}</td>
                      <td>{meter.zoneName}</td>
                      <td>
                        <StatusBadge
                          label={statusLabels[meter.status]}
                          tone={statusTones[meter.status]}
                        />
                      </td>
                      <td>{meter.lastReading.toLocaleString("en-IN")}</td>
                      <td>{formatLastUpdated(meter.lastReadingAt)}</td>
                    </tr>
                  ))
                ) : (
                  <tr>
                    <td colSpan={6}>No meters found.</td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
          {result && result.totalPages > 1 && (
            <nav className="data-table__pagination" aria-label="Meter pagination">
              <span>
                Showing {(page - 1) * PAGE_SIZE + 1}-
                {Math.min(page * PAGE_SIZE, result.totalCount)} of {result.totalCount}
              </span>
              <button
                type="button"
                onClick={() => setPage((current) => current - 1)}
                disabled={page <= 1 || isLoading}
              >
                Previous
              </button>
              <span>Page {page} of {result.totalPages}</span>
              <button
                type="button"
                onClick={() => setPage((current) => current + 1)}
                disabled={page >= result.totalPages || isLoading}
              >
                Next
              </button>
            </nav>
          )}
        </>
      )}
      {isAddMeterOpen && zoneId && (
        <AddMeterDialog
          isOpen
          zoneId={zoneId}
          onClose={() => setIsAddMeterOpen(false)}
        />
      )}
    </section>
  );
}
