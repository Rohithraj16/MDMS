import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import CsvImportModal, { type CsvImportPreviewView } from "../../../shared/components/CsvImportModal";
import "../../../shared/components/DataTable.css";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import AddMeterDialog from "../components/AddMeterDialog";
import {
  getMetersPaged,
  type ZoneMeterSortKey,
  type ZoneMetersPageResult,
} from "../services/metersApi";
import {
  confirmMeterImport,
  exportMetersCsv,
  previewMeterImport,
  type MeterImportPreviewResponse,
} from "../services/zoneApi";
import type { MeterStatus } from "../types/Meter";
import "./MetersPage.css";

type MeterFilter = "all" | MeterStatus;

const statusTones: Record<MeterStatus, StatusBadgeTone> = {
  Active: "active",
  Inactive: "inactive",
  Maintenance: "maintenance",
};

const meterTabs: TabItem<MeterFilter>[] = [
  { value: "all", label: "All meters" },
  { value: "Active", label: "Active" },
  { value: "Maintenance", label: "Maintenance" },
  { value: "Inactive", label: "Inactive" },
];

export default function MetersPage() {
  const { error: toastError, success: toastSuccess } = useToast();
  const [filter, setFilter] = useState<MeterFilter>("all");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [sortBy, setSortBy] = useState<ZoneMeterSortKey>("meterNumber");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");
  const [page, setPage] = useState(1);
  const pageSize = 10;

  const [metersResult, setMetersResult] = useState<{
    key: string;
    data?: ZoneMetersPageResult;
    error?: string;
  } | null>(null);
  const [refreshKey, setRefreshKey] = useState(0);
  const [isAddMeterOpen, setIsAddMeterOpen] = useState(false);
  const [isImportOpen, setIsImportOpen] = useState(false);
  const [isExporting, setIsExporting] = useState(false);
  const lastPreviewRef = useRef<MeterImportPreviewResponse | null>(null);

  useEffect(() => {
    const timer = setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 250);
    return () => clearTimeout(timer);
  }, [searchInput]);

  const requestKey = `${refreshKey}|${filter}|${search}|${sortBy}|${sortDir}|${page}`;
  const currentData = metersResult?.key === requestKey ? metersResult.data : undefined;
  const meters = currentData?.items ?? [];
  const totalCount = currentData?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const isLoading = metersResult?.key !== requestKey;
  const loadError =
    metersResult?.key === requestKey ? (metersResult.error ?? null) : null;

  useEffect(() => {
    const controller = new AbortController();

    getMetersPaged(
      { page, pageSize, search, status: filter, sortBy, sortDir },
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
  }, [filter, page, pageSize, requestKey, search, sortBy, sortDir]);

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
    setIsExporting(true);
    try {
      const apiStatus =
        filter === "all"
          ? undefined
          : filter === "Maintenance"
            ? "Faulty"
            : filter;
      await exportMetersCsv({
        status: apiStatus,
        search: search || undefined,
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

  return (
    <section>
      <PageHeader
        title="Zone Meter Management"
        subtitle="Meters loaded from the MDMS API with server-side filtering and pagination."
        actions={
          <div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
            <button
              className="zone-meters__add-button"
              type="button"
              disabled={isExporting}
              onClick={() => void handleExportCsv()}
            >
              {isExporting ? "Exporting…" : "Export CSV"}
            </button>
            <button
              className="zone-meters__add-button"
              type="button"
              onClick={() => setIsImportOpen(true)}
            >
              Import CSV
            </button>
            <button
              className="zone-meters__add-button"
              type="button"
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
        onChange={(next) => {
          setFilter(next);
          setPage(1);
        }}
        ariaLabel="Filter meters by status"
      />
      <div className="data-table-container">
        <input
          type="search"
          aria-label="Search zone meters"
          placeholder="Search by meter number or customer..."
          value={searchInput}
          onChange={(event) => setSearchInput(event.target.value)}
        />
        {isLoading ? (
          <p role="status">Loading meters...</p>
        ) : loadError ? (
          <p role="alert">{loadError}</p>
        ) : meters.length === 0 ? (
          <p>No meters matched the selected filter.</p>
        ) : (
          <>
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col" aria-sort={sortBy === "meterNumber" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="data-table__sort-button" onClick={() => handleSort("meterNumber")}>
                      Meter ID {sortBy === "meterNumber" ? (sortDir === "asc" ? "↑" : "↓") : ""}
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
                  <th scope="col">Last Updated</th>
                </tr>
              </thead>
              <tbody>
                {meters.map((meter) => (
                  <tr key={meter.id}>
                    <td>
                      <Link to={`/zone/meters/${encodeURIComponent(meter.id)}`}>
                        {meter.meterNumber ?? meter.id}
                      </Link>
                    </td>
                    <td>{meter.ownerName}</td>
                    <td>{meter.zone}</td>
                    <td>
                      <StatusBadge
                        label={meter.status}
                        tone={statusTones[meter.status]}
                      />
                    </td>
                    <td>{meter.readingKwh}</td>
                    <td>{meter.lastUpdated}</td>
                  </tr>
                ))}
              </tbody>
            </table>

            {totalCount > 0 && (
              <nav className="data-table__pagination" aria-label="Zone meters pagination">
                <span>
                  Showing {(page - 1) * pageSize + 1}-{Math.min(page * pageSize, totalCount)} of {totalCount}
                </span>
                <button
                  type="button"
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                  disabled={page <= 1}
                >
                  Previous
                </button>
                <span>
                  Page {page} of {totalPages}
                </span>
                <button
                  type="button"
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                  disabled={page >= totalPages}
                >
                  Next
                </button>
              </nav>
            )}
          </>
        )}
      </div>
      {isAddMeterOpen && (
        <AddMeterDialog
          isOpen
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
    </section>
  );
}
