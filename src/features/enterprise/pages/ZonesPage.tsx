import { useEffect, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getZones } from "../services/zonesApi";
import type { ZoneDto } from "../types/Enterprise";
import "./ZonesPage.css";

const PAGE_SIZE = 10;

const columns: EnterpriseDataTableColumn<ZoneDto>[] = [
  { key: "id", header: "Zone ID" },
  {
    key: "name",
    header: "Zone Name",
    sortBy: "name",
    render: (zone) => (
      <div className="zone-name-cell">
        <span className="zone-name-cell__icon">📍</span>
        <strong>{zone.name}</strong>
      </div>
    ),
  },
  { key: "adminName", header: "Assigned Admin" },
  {
    key: "totalMeters",
    header: "Total Meters",
    sortBy: "totalMeters",
    render: (zone) => zone.totalMeters.toLocaleString("en-IN"),
  },
  { key: "location", header: "Location", sortBy: "location" },
  {
    key: "status",
    header: "Status",
    sortBy: "status",
    render: (zone) => (
      <StatusBadge
        label={zone.status === 0 ? "Active" : "Inactive"}
        tone={zone.status === 0 ? "active" : "inactive"}
      />
    ),
  },
  {
    key: "id",
    id: "actions",
    header: "Action",
    render: (zone) => (
      <Link
        to={`/enterprise/zones/${encodeURIComponent(zone.id)}`}
        className="zone-view-link"
      >
        View details <span>→</span>
      </Link>
    ),
  },
];

type ZoneStatusFilter = "" | "Active" | "Inactive";

export default function ZonesPage() {
  const [statusFilter, setStatusFilter] = useState<ZoneStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("name");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");
  const [showForm, setShowForm] = useState(false);
  const { success: toastSuccess, error: toastError } = useToast();
  const requestKey = JSON.stringify([
    search,
    statusFilter,
    page,
    sortBy,
    sortDir,
  ]);
  const request = useApiRequest(requestKey, (signal) =>
    getZones(
      {
        page,
        pageSize: PAGE_SIZE,
        search: search.trim() || undefined,
        status: statusFilter || undefined,
        sortBy,
        sortDir,
      },
      signal,
    ),
  );
  const result = request.data;
  const activeCount =
    result?.items.filter((zone) => zone.status === 0).length ?? 0;
  const inactiveCount =
    result?.items.filter((zone) => zone.status === 1).length ?? 0;

  useEffect(() => {
    if (!showForm) return;

    function handleEscape(event: KeyboardEvent) {
      if (event.key === "Escape") setShowForm(false);
    }

    document.addEventListener("keydown", handleEscape);
    return () => document.removeEventListener("keydown", handleEscape);
  }, [showForm]);

  function handleFormSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const formData = new FormData(event.currentTarget);
    const name = String(formData.get("name") ?? "").trim();
    const adminName = String(formData.get("adminName") ?? "").trim();
    const location = String(formData.get("location") ?? "").trim();
    const pincode = String(formData.get("pincode") ?? "").trim();

    if (!name || !adminName || !location || !/^\d{6}$/.test(pincode)) {
      toastError("Enter a zone name, administrator, location, and valid 6-digit pincode.");
      return;
    }

    toastSuccess("Zone details validated. No changes were saved.");
    setShowForm(false);
  }

  return (
    <main className="zones-page">
      <PageHeader
        title="Zone Management"
        subtitle="View operational zones, administrators and meter distribution."
        actions={
          <button
            type="button"
            className="zones-add-button"
            onClick={() => setShowForm(true)}
          >
            <span>＋</span> Add New Zone
          </button>
        }
      />

      <section className="zones-stats" aria-label="Zone summary">
        <StatCard
          label="Zones matching filters"
          value={result?.totalCount.toLocaleString("en-IN") ?? "…"}
          description="Server-filtered zone records"
          icon="🌐"
          accent="blue"
        />
        <StatCard
          label="Active on this page"
          value={request.isLoading ? "…" : activeCount}
          description="Current API page"
          icon="✓"
          accent="green"
        />
        <StatCard
          label="Inactive on this page"
          value={request.isLoading ? "…" : inactiveCount}
          description="Current API page"
          icon="○"
          accent="orange"
        />
      </section>

      <section className="zones-table-panel">
        <div className="zones-table-heading">
          <div>
            <h2>All Zones</h2>
            <p>Search, filter, sort and page through registered zones.</p>
          </div>
          <label className="zones-filter">
            <span>Status:</span>
            <select
              value={statusFilter}
              onChange={(event) => {
                setStatusFilter(event.target.value as ZoneStatusFilter);
                setPage(1);
              }}
            >
              <option value="">All statuses</option>
              <option value="Active">Active</option>
              <option value="Inactive">Inactive</option>
            </select>
          </label>
        </div>

        <label className="zones-filter">
          <span>Search zones:</span>
          <input
            type="search"
            value={search}
            onChange={(event) => {
              setSearch(event.target.value);
              setPage(1);
            }}
            placeholder="Search zone or location"
          />
        </label>

        {request.isLoading ? (
          <p role="status">Loading zones…</p>
        ) : request.error ? (
          <div role="alert">
            <p>{request.error}</p>
            <button type="button" onClick={request.retry}>Try again</button>
          </div>
        ) : result ? (
          <EnterpriseDataTable
            data={result.items}
            columns={columns}
            getRowKey={(zone) => zone.id}
            page={page}
            pageSize={PAGE_SIZE}
            totalCount={result.totalCount}
            sortBy={sortBy}
            sortDir={sortDir}
            isLoading={request.isLoading}
            onPageChange={setPage}
            onSortChange={(nextSortBy, nextSortDir) => {
              setSortBy(nextSortBy);
              setSortDir(nextSortDir);
              setPage(1);
            }}
          />
        ) : (
          <p role="status">No zone data is available.</p>
        )}
      </section>

      {showForm && (
        <div
          className="zones-modal-overlay"
          onMouseDown={(event) => {
            if (event.target === event.currentTarget) setShowForm(false);
          }}
        >
          <section
            className="zones-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="zones-modal-title"
          >
            <div className="zones-form-heading">
              <div>
                <h2 id="zones-modal-title">Add New Zone</h2>
                <p>Validate the basic information for a new operational zone.</p>
              </div>
              <button
                type="button"
                className="zones-close-button"
                onClick={() => setShowForm(false)}
                aria-label="Close form"
              >
                ×
              </button>
            </div>
            <form onSubmit={handleFormSubmit} className="zones-form" noValidate>
              <label>
                Zone Name
                <input name="name" autoFocus />
              </label>
              <label>
                Assigned Admin
                <input name="adminName" />
              </label>
              <label>
                Location
                <input name="location" />
              </label>
              <label>
                Pincode
                <input
                  name="pincode"
                  maxLength={6}
                  inputMode="numeric"
                  placeholder="6-digit pincode"
                />
              </label>
              <div className="zones-form-actions">
                <button
                  type="button"
                  className="zones-cancel-button"
                  onClick={() => setShowForm(false)}
                >
                  Cancel
                </button>
                <button type="submit" className="zones-submit-button">
                  Validate Details
                </button>
              </div>
            </form>
          </section>
        </div>
      )}
    </main>
  );
}
