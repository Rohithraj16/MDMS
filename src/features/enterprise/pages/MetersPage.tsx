import { useState } from "react";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getEnterpriseDashboard } from "../services/dashboardApi";
import { getMeters } from "../services/metersApi";
import { getZones } from "../services/zonesApi";
import type {
  EnterpriseDashboardDto,
  MeterListItemDto,
  MeterStatus,
  MeterStatusFilter,
  ZoneDto,
} from "../types/Enterprise";
import "./MetersPage.css";

const PAGE_SIZE = 10;

const meterStatusLabel: Record<MeterStatus, string> = {
  0: "Active",
  1: "Inactive",
  2: "Faulty",
  3: "Retired",
};

const meterStatusTone: Record<MeterStatus, StatusBadgeTone> = {
  0: "active",
  1: "inactive",
  2: "danger",
  3: "neutral",
};

const columns: EnterpriseDataTableColumn<MeterListItemDto>[] = [
  {
    key: "meterNumber",
    header: "Meter",
    sortBy: "meterNumber",
    render: (meter) => <strong className="meter-id">{meter.meterNumber}</strong>,
  },
  { key: "ownerName", header: "Consumer", sortBy: "ownerName" },
  { key: "zoneName", header: "Zone", sortBy: "zoneName" },
  {
    key: "lastReading",
    header: "Reading (kWh)",
    sortBy: "lastReading",
    render: (meter) => `${meter.lastReading.toLocaleString("en-IN")} kWh`,
  },
  {
    key: "status",
    header: "Status",
    sortBy: "status",
    render: (meter) => (
      <StatusBadge
        label={meterStatusLabel[meter.status]}
        tone={meterStatusTone[meter.status]}
      />
    ),
  },
];

const zoneColors = ["#3b82f6", "#8b5cf6", "#06b6d4", "#10b981", "#f59e0b"];

function getZoneColors(zones: EnterpriseDashboardDto["consumptionPerZone"]) {
  return new Map(
    zones.map((zone, index) => [
      zone.zoneId,
      zoneColors[index % zoneColors.length],
    ]),
  );
}

export default function MetersPage() {
  const [zoneId, setZoneId] = useState("");
  const [status, setStatus] = useState<"" | MeterStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("meterNumber");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");

  const zonesRequest = useApiRequest("meter-zone-options", (signal) =>
    getZones({ page: 1, pageSize: 100, sortBy: "name", sortDir: "asc" }, signal),
  );
  const dashboardRequest = useApiRequest("meter-zone-consumption", (signal) =>
    getEnterpriseDashboard(signal),
  );
  const requestKey = JSON.stringify([
    zoneId,
    status,
    search,
    page,
    sortBy,
    sortDir,
  ]);
  const metersRequest = useApiRequest(requestKey, (signal) =>
    getMeters(
      {
        page,
        pageSize: PAGE_SIZE,
        zoneId: zoneId || undefined,
        status: status || undefined,
        search: search.trim() || undefined,
        sortBy,
        sortDir,
      },
      signal,
    ),
  );

  const meters = metersRequest.data;
  const zoneConsumption = dashboardRequest.data?.consumptionPerZone ?? [];
  const maxConsumption = Math.max(
    0,
    ...zoneConsumption.map((zone) => zone.totalConsumptionKwh),
  );
  const colorsByZone = getZoneColors(zoneConsumption);

  return (
    <main className="meters-page">
      <PageHeader
        title="Enterprise Meter Management"
        subtitle="Monitor meter inventory and consumption across all zones."
      />

      <section className="meters-stats">
        <StatCard
          label="Meters matching filters"
          value={meters?.totalCount.toLocaleString("en-IN") ?? "…"}
          description="Server-filtered meter records"
          icon="⚡"
          accent="blue"
        />
      </section>

      <section className="meters-chart-panel">
        <div className="meters-section-heading">
          <div>
            <h2>Consumption by Zone</h2>
            <p>Measured month-to-date energy consumption.</p>
          </div>
          <span className="meters-chart-unit">kWh</span>
        </div>

        {dashboardRequest.isLoading ? (
          <p role="status">Loading zone consumption…</p>
        ) : dashboardRequest.error ? (
          <div role="alert">
            <p>{dashboardRequest.error}</p>
            <button type="button" onClick={dashboardRequest.retry}>Try again</button>
          </div>
        ) : zoneConsumption.length === 0 ? (
          <p role="status">No zone consumption data is available.</p>
        ) : (
          <div className="meters-chart">
            {zoneConsumption.map((zone) => (
              <div className="meters-chart-row" key={zone.zoneId}>
                <div className="meters-chart-label">
                  <span>{zone.zoneName}</span>
                  <strong>
                    {zone.totalConsumptionKwh.toLocaleString("en-IN")} kWh
                  </strong>
                </div>
                <div
                  className="meters-chart-track"
                  role="img"
                  aria-label={`${zone.zoneName}: ${zone.totalConsumptionKwh} kilowatt hours`}
                >
                  <div
                    className="meters-chart-bar"
                    style={{
                      width: maxConsumption
                        ? `${(zone.totalConsumptionKwh / maxConsumption) * 100}%`
                        : "0%",
                      backgroundColor: colorsByZone.get(zone.zoneId),
                    }}
                  />
                </div>
              </div>
            ))}
          </div>
        )}
        {zoneConsumption.length > 0 && (
          <div className="meters-chart-footer">
            <span>Month-to-date total</span>
            <strong>
              {zoneConsumption
                .reduce((total, zone) => total + zone.totalConsumptionKwh, 0)
                .toLocaleString("en-IN")}{" "}
              kWh
            </strong>
          </div>
        )}
      </section>

      <section className="meters-table-panel">
        <div className="meters-section-heading">
          <div>
            <h2>Meter Inventory</h2>
            <p>Filter and page through meter records using the API.</p>
          </div>
          {meters && (
            <span className="meters-record-count">
              {meters.totalCount.toLocaleString("en-IN")} meters
            </span>
          )}
        </div>

        <div className="meters-filters">
          <label>
            <span>Filter by Zone</span>
            <select
              value={zoneId}
              onChange={(event) => {
                setZoneId(event.target.value);
                setPage(1);
              }}
            >
              <option value="">All Zones</option>
              {(zonesRequest.data?.items ?? []).map((zone: ZoneDto) => (
                <option value={zone.id} key={zone.id}>
                  {zone.name}
                </option>
              ))}
            </select>
          </label>

          <label>
            <span>Filter by Status</span>
            <select
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as "" | MeterStatusFilter);
                setPage(1);
              }}
            >
              <option value="">All statuses</option>
              <option value="Active">Active</option>
              <option value="Inactive">Inactive</option>
              <option value="Faulty">Faulty</option>
              <option value="Retired">Retired</option>
            </select>
          </label>

          <label>
            <span>Search meters or consumers</span>
            <input
              type="search"
              value={search}
              onChange={(event) => {
                setSearch(event.target.value);
                setPage(1);
              }}
            />
          </label>

          <button
            type="button"
            className="meters-reset-button"
            onClick={() => {
              setZoneId("");
              setStatus("");
              setSearch("");
              setPage(1);
            }}
          >
            Reset Filters
          </button>
        </div>

        {zonesRequest.error && (
          <p role="alert">Zone filters could not be loaded: {zonesRequest.error}</p>
        )}
        {metersRequest.isLoading ? (
          <p role="status">Loading meters…</p>
        ) : metersRequest.error ? (
          <div role="alert">
            <p>{metersRequest.error}</p>
            <button type="button" onClick={metersRequest.retry}>Try again</button>
          </div>
        ) : meters ? (
          <EnterpriseDataTable
            data={meters.items}
            columns={columns}
            getRowKey={(meter) => meter.id}
            page={page}
            pageSize={PAGE_SIZE}
            totalCount={meters.totalCount}
            sortBy={sortBy}
            sortDir={sortDir}
            isLoading={metersRequest.isLoading}
            onPageChange={setPage}
            onSortChange={(nextSortBy, nextSortDir) => {
              setSortBy(nextSortBy);
              setSortDir(nextSortDir);
              setPage(1);
            }}
          />
        ) : (
          <p role="status">No meter data is available.</p>
        )}
      </section>
    </main>
  );
}
