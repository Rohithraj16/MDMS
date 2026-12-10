import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import CsvImportModal, { type CsvImportPreviewView } from "../../../shared/components/CsvImportModal";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import "../../../shared/components/DataTable.css";
import Modal from "../../../shared/pages/Modal";
import AddMeterDialog from "../components/AddMeterDialog";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getMeters, updateMeterStatus, type ZoneMeterSortKey } from "../services/metersApi";
import {
  confirmMeterImport,
  exportMetersCsv,
  previewMeterImport,
  type MeterImportPreviewResponse,
} from "../services/zoneApi";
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
  return value ? new Date(value).toLocaleString("en-IN") : "—";
}

export default function MetersPage() {
  const { error: toastError, success: toastSuccess } = useToast();
  const zoneId = useActiveZoneId();
  const [filter, setFilter] = useState<MeterFilter>("all");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [sortBy, setSortBy] = useState<ZoneMeterSortKey>("meterNumber");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");
  const [page, setPage] = useState(1);
  const [refreshKey, setRefreshKey] = useState(0);
  const [metersResult, setMetersResult] = useState<{
    key: string;
    data?: PagedResultDto<MeterListItemDto>;
    error?: string;
  }>({ key: "" });
  const [isAddMeterOpen, setIsAddMeterOpen] = useState(false);
  const [isImportOpen, setIsImportOpen] = useState(false);
  const [isExporting, setIsExporting] = useState(false);
  const [statusModal, setStatusModal] = useState<{
    meter: MeterListItemDto;
    targetStatus: MeterStatusFilter;
  } | null>(null);
  const [statusReason, setStatusReason] = useState("");
  const [statusError, setStatusError] = useState("");
  const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);
  const lastPreviewRef = useRef<MeterImportPreviewResponse | null>(null);

  useEffect(() => {
    const timer = setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 250);
    return () => clearTimeout(timer);
  }, [searchInput]);

  const requestKey = `${zoneId ?? ""}:${filter}:${search}:${sortBy}:${sortDir}:${page}:${refreshKey}`;
  const isCurrentRequest = metersResult.key === requestKey;
  const result = isCurrentRequest ? metersResult.data : undefined;
  const isLoading = Boolean(zoneId) && !isCurrentRequest;
  const loadError = zoneId
    ? isCurrentRequest
      ? (metersResult.error ?? null)
      : null
    : "A signed-in zone-admin account is required to load meters.";

  useEffect(() => {
    if (!zoneId) return;
    const controller = new AbortController();

    getMeters(
      {
        zoneId,
        page,
        pageSize: PAGE_SIZE,
        search,
        status: filter === "all" ? undefined : filter,
        sortBy,
        sortDir,
      },
      controller.signal,
    )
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
  }, [filter, page, requestKey, search, sortBy, sortDir, zoneId]);

  function handleSort(column: ZoneMeterSortKey) {
    if (sortBy === column) {
      setSortDir((prev) => (prev === "asc" ? "desc" : "asc"));
    } else {
      setSortBy(column);
      setSortDir("asc");
    }
    setPage(1);
  }

  async function handleExportCsv() {
    if (!zoneId) return;
    setIsExporting(true);
    try {
      await exportMetersCsv({
        zoneId,
        status: filter === "all" ? undefined : filter,
        search: search || undefined,
        sortBy,
        sortDir,
      });
      toastSuccess("Meters CSV exported.");
    } catch (error: unknown) {
      toastError(getErrorMessage(error));
    } finally {
      setIsExporting(false);
    }
  }

  async function handlePreviewImport(file: File): Promise<CsvImportPreviewView> {
    const preview = await previewMeterImport(file);
    lastPreviewRef.current = preview;
    return {
      isValid: preview.isValid,
      policy: preview.policy,
      totalRows: preview.totalRows,
      validCount: preview.validCount,
      errorCount: preview.errorCount,
      fileErrors: preview.fileErrors,
      rows: preview.rows.map((r) => ({
        rowNumber: r.rowNumber,
        summary: `${r.meterNumber} -> ${r.customerEmail} (${r.resolvedZoneName ?? "Unresolved"})`,
        errors: r.errors,
        isValid: r.isValid,
      })),
    };
  }

  async function handleConfirmImport() {
    if (!lastPreviewRef.current) {
      return { succeeded: false, importedCount: 0, errors: ["Preview is missing."] };
    }
    return confirmMeterImport(lastPreviewRef.current);
  }

  async function handleStatusSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!statusModal || isUpdatingStatus) return;

    const isDeactivating = statusModal.targetStatus !== "Active";
    if (isDeactivating && statusReason.trim().length < 3) {
      setStatusError("Please provide a deactivation reason (at least 3 characters).");
      return;
    }

    setStatusError("");
    setIsUpdatingStatus(true);
    try {
      await updateMeterStatus(
        statusModal.meter.id,
        statusModal.targetStatus,
        isDeactivating ? statusReason.trim() : undefined,
      );
      toastSuccess(
        statusModal.targetStatus === "Active"
          ? `Meter ${statusModal.meter.meterNumber} activated.`
          : `Meter ${statusModal.meter.meterNumber} deactivated.`,
      );
      setStatusModal(null);
      setStatusReason("");
      setRefreshKey((k) => k + 1);
    } catch (err: unknown) {
      const msg = getErrorMessage(err);
      setStatusError(msg);
      toastError(msg);
    } finally {
      setIsUpdatingStatus(false);
    }
  }

  return (
    <section>
      <PageHeader
        title="Zone Meter Management"
        subtitle="Meters loaded from the MDMS API with server-side filtering, sorting and pagination."
        actions={
          <div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
            <button
              className="zone-meters__add-button"
              type="button"
              disabled={!zoneId || isExporting}
              onClick={() => void handleExportCsv()}
            >
              {isExporting ? "Exporting…" : "Export CSV"}
            </button>
            <button
              className="zone-meters__add-button"
              type="button"
              disabled={!zoneId}
              onClick={() => setIsImportOpen(true)}
            >
              Import CSV
            </button>
            <button
              className="zone-meters__add-button"
              type="button"
              disabled={!zoneId}
              onClick={() => setIsAddMeterOpen(true)}
            >
              Add Meter
            </button>
          </div>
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
          aria-label="Search zone meters"
          value={searchInput}
          onChange={(event) => setSearchInput(event.target.value)}
          placeholder="Search by meter number or customer..."
        />
      </label>
      {isLoading ? (
        <p role="status">Loading meters...</p>
      ) : loadError ? (
        <div role="alert">
          <span>{loadError}</span>
          {zoneId && (
            <button type="button" onClick={() => setRefreshKey((value) => value + 1)}>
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
                  <th scope="col" aria-sort={sortBy === "meterNumber" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="data-table__sort-button" onClick={() => handleSort("meterNumber")}>
                      Meter {sortBy === "meterNumber" ? (sortDir === "asc" ? "↑" : "↓") : ""}
                    </button>
                  </th>
                  <th scope="col" aria-sort={sortBy === "ownerName" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="data-table__sort-button" onClick={() => handleSort("ownerName")}>
                      Customer {sortBy === "ownerName" ? (sortDir === "asc" ? "↑" : "↓") : ""}
                    </button>
                  </th>
                  <th scope="col" aria-sort={sortBy === "zoneName" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="data-table__sort-button" onClick={() => handleSort("zoneName")}>
                      Zone {sortBy === "zoneName" ? (sortDir === "asc" ? "↑" : "↓") : ""}
                    </button>
                  </th>
                  <th scope="col" aria-sort={sortBy === "status" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="data-table__sort-button" onClick={() => handleSort("status")}>
                      Status {sortBy === "status" ? (sortDir === "asc" ? "↑" : "↓") : ""}
                    </button>
                  </th>
                  <th scope="col" aria-sort={sortBy === "lastReading" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="data-table__sort-button" onClick={() => handleSort("lastReading")}>
                      Reading (kWh) {sortBy === "lastReading" ? (sortDir === "asc" ? "↑" : "↓") : ""}
                    </button>
                  </th>
                  <th scope="col">Last updated</th>
                  <th scope="col">Actions</th>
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
                        {meter.deactivatedReason && (
                          <div><small>{meter.deactivatedReason}</small></div>
                        )}
                      </td>
                      <td>{meter.lastReading.toLocaleString("en-IN")}</td>
                      <td>{formatLastUpdated(meter.lastReadingAt)}</td>
                      <td>
                        <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
                          <Link to={`/zone/meters/${encodeURIComponent(meter.id)}`}>Details</Link>
                          {meter.status === 0 ? (
                            <button
                              type="button"
                              onClick={() => {
                                setStatusModal({ meter, targetStatus: "Inactive" });
                                setStatusReason("");
                                setStatusError("");
                              }}
                            >
                              Deactivate
                            </button>
                          ) : meter.status !== 3 ? (
                            <button
                              type="button"
                              onClick={() => {
                                setStatusModal({ meter, targetStatus: "Active" });
                                setStatusReason("");
                                setStatusError("");
                              }}
                            >
                              Activate
                            </button>
                          ) : null}
                        </div>
                      </td>
                    </tr>
                  ))
                ) : (
                  <tr>
                    <td colSpan={7}>No meters found.</td>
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
          onCreated={() => {
            setIsAddMeterOpen(false);
            setPage(1);
            setRefreshKey((current) => current + 1);
          }}
        />
      )}
      <CsvImportModal
        isOpen={isImportOpen}
        title="Import Meters from CSV"
        description="Upload a CSV file to validate and preview meters before saving."
        requiredColumnsHint="Required columns: MeterNumber, CustomerEmail. Optional: TariffCategory, Status, InitialReading, InstalledDate, ZoneName."
        onClose={() => setIsImportOpen(false)}
        onPreview={handlePreviewImport}
        onConfirm={handleConfirmImport}
        onImported={() => {
          setPage(1);
          setRefreshKey((current) => current + 1);
        }}
      />

      <Modal
        isOpen={Boolean(statusModal)}
        onClose={() => !isUpdatingStatus && setStatusModal(null)}
        title={
          statusModal?.targetStatus === "Active"
            ? `Activate meter ${statusModal.meter.meterNumber}?`
            : `Deactivate meter ${statusModal?.meter.meterNumber}?`
        }
      >
        {statusModal && (
          <form onSubmit={(e) => void handleStatusSubmit(e)} style={{ display: "grid", gap: 12 }}>
            <p style={{ margin: 0 }}>
              {statusModal.targetStatus === "Active"
                ? `Reactivate meter ${statusModal.meter.meterNumber} for billing and automated readings?`
                : `Deactivating meter ${statusModal.meter.meterNumber} excludes it from future billing and reading ingestion.`}
            </p>
            {statusModal.targetStatus !== "Active" && (
              <label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
                <span>Deactivation reason (required)</span>
                <textarea
                  required
                  minLength={3}
                  maxLength={500}
                  value={statusReason}
                  onChange={(e) => setStatusReason(e.target.value)}
                  placeholder="Specify why this meter is being deactivated..."
                  style={{ minHeight: 84, padding: 8, borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
                />
              </label>
            )}
            {statusError && <p role="alert" style={{ margin: 0, color: "var(--danger-text)" }}>{statusError}</p>}
            <div className="modal__footer">
              <button type="button" onClick={() => setStatusModal(null)} disabled={isUpdatingStatus}>Cancel</button>
              <button
                type="submit"
                disabled={isUpdatingStatus}
                className={statusModal.targetStatus === "Active" ? "zone-meters__import-button" : "confirm-dialog__danger"}
              >
                {isUpdatingStatus ? "Updating…" : statusModal.targetStatus === "Active" ? "Confirm Activate" : "Confirm Deactivate"}
              </button>
            </div>
          </form>
        )}
      </Modal>
    </section>
  );
}
