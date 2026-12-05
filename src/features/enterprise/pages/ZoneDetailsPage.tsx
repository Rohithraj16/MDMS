import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import Tabs from "../../../shared/components/Tabs";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getMeters } from "../services/metersApi";
import { getUsers } from "../services/usersApi";
import { getZone } from "../services/zonesApi";
import type {
  MeterListItemDto,
  MeterStatus,
  UserListItemDto,
  UserRole,
  UserStatus,
} from "../types/Enterprise";
import "./ZoneDetailsPage.css";

const PAGE_SIZE = 10;

type ZoneDetailTab = "meters" | "users";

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

const userRoleLabel: Record<UserRole, string> = {
  0: "Consumer",
  1: "Zone Admin",
  2: "Enterprise Admin",
};

const userStatusLabel: Record<UserStatus, string> = {
  0: "Active",
  1: "Inactive",
};

const meterColumns: EnterpriseDataTableColumn<MeterListItemDto>[] = [
  { key: "meterNumber", header: "Meter", sortBy: "meterNumber" },
  { key: "ownerName", header: "Customer", sortBy: "ownerName" },
  { key: "zoneName", header: "Zone", sortBy: "zoneName" },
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
  {
    key: "lastReading",
    header: "Reading (kWh)",
    sortBy: "lastReading",
    render: (meter) => meter.lastReading.toLocaleString("en-IN"),
  },
];

const userColumns: EnterpriseDataTableColumn<UserListItemDto>[] = [
  { key: "id", header: "User ID" },
  { key: "name", header: "Name", sortBy: "name" },
  { key: "email", header: "Email", sortBy: "email" },
  {
    key: "role",
    header: "Role",
    sortBy: "role",
    render: (user) => userRoleLabel[user.role],
  },
  {
    key: "status",
    header: "Status",
    sortBy: "status",
    render: (user) => (
      <StatusBadge
        label={userStatusLabel[user.status]}
        tone={user.status === 0 ? "active" : "inactive"}
      />
    ),
  },
];

export default function ZoneDetailsPage() {
  const { zoneId } = useParams<{ zoneId: string }>();
  const [activeTab, setActiveTab] = useState<ZoneDetailTab>("meters");
  const [meterPage, setMeterPage] = useState(1);
  const [meterSearch, setMeterSearch] = useState("");
  const [meterSortBy, setMeterSortBy] = useState("meterNumber");
  const [meterSortDir, setMeterSortDir] = useState<"asc" | "desc">("asc");
  const [userPage, setUserPage] = useState(1);
  const [userSearch, setUserSearch] = useState("");
  const [userSortBy, setUserSortBy] = useState("name");
  const [userSortDir, setUserSortDir] = useState<"asc" | "desc">("asc");

  const zoneRequest = useApiRequest(zoneId ?? "", (signal) =>
    getZone(zoneId ?? "", signal),
  );
  const meterKey = zoneId
    ? JSON.stringify(["zone-meters", zoneId, meterPage, meterSearch, meterSortBy, meterSortDir])
    : "";
  const meterRequest = useApiRequest(meterKey, (signal) =>
    getMeters(
      {
        page: meterPage,
        pageSize: PAGE_SIZE,
        search: meterSearch.trim() || undefined,
        zoneId,
        sortBy: meterSortBy,
        sortDir: meterSortDir,
      },
      signal,
    ),
  );
  const userKey = zoneId
    ? JSON.stringify(["zone-users", zoneId, userPage, userSearch, userSortBy, userSortDir])
    : "";
  const userRequest = useApiRequest(userKey, (signal) =>
    getUsers(
      {
        page: userPage,
        pageSize: PAGE_SIZE,
        search: userSearch.trim() || undefined,
        zoneId,
        sortBy: userSortBy,
        sortDir: userSortDir,
      },
      signal,
    ),
  );

  const zone = zoneRequest.data;
  const meters = meterRequest.data;
  const users = userRequest.data;
  const tabs = [
    { value: "meters" as const, label: "Meters" },
    { value: "users" as const, label: "Users" },
  ];

  return (
    <main className="zone-details-page">
      <div className="zone-breadcrumb">
        <Link to="/enterprise/zones">Zone Management</Link>
        <span>/</span>
        <span>{zone?.name ?? "Zone details"}</span>
      </div>

      <PageHeader
        title={zone ? `${zone.name} Zone` : "Zone Details"}
        subtitle="Zone overview, meter activity and assigned users."
        actions={
          <Link to="/enterprise/zones" className="zone-back-button">
            ← All Zones
          </Link>
        }
      />

      {zoneRequest.isLoading ? (
        <p role="status">Loading zone details…</p>
      ) : zoneRequest.error ? (
        <div role="alert">
          <p>{zoneRequest.error}</p>
          <button type="button" onClick={zoneRequest.retry}>Try again</button>
        </div>
      ) : !zone ? (
        <p role="status">No zone data is available.</p>
      ) : (
        <>
          <section className="zone-overview-card">
            <div className="zone-overview-main">
              <div className="zone-overview-icon">📍</div>
              <div>
                <span className="zone-overview-label">OPERATIONAL ZONE</span>
                <h2>{zone.name}</h2>
                <p>{zone.location}</p>
              </div>
            </div>
            <StatusBadge
              label={zone.status === 0 ? "Active" : "Inactive"}
              tone={zone.status === 0 ? "active" : "inactive"}
            />
            <div className="zone-overview-meta">
              <div><span>Zone ID</span><strong>{zone.id}</strong></div>
              <div><span>Assigned Admin</span><strong>{zone.adminName || "—"}</strong></div>
              <div><span>Pincode</span><strong>{zone.pincode}</strong></div>
            </div>
          </section>

          <section className="zone-details-stats">
            <StatCard
              label="Total Meters"
              value={zone.totalMeters.toLocaleString("en-IN")}
              description="Registered in this zone"
              icon="⚡"
              accent="blue"
            />
            <StatCard
              label="Meters matching search"
              value={meterRequest.isLoading ? "…" : (meters?.totalCount ?? 0)}
              description="Server-filtered meter records"
              icon="✓"
              accent="green"
            />
            <StatCard
              label="Users matching search"
              value={userRequest.isLoading ? "…" : (users?.totalCount ?? 0)}
              description="Server-filtered user records"
              icon="👥"
              accent="blue"
            />
          </section>

          <section className="zone-records-panel">
            <div className="zone-records-heading">
              <div>
                <h2>Zone Records</h2>
                <p>Explore the meters and users associated with this zone.</p>
              </div>
            </div>
            <Tabs
              items={tabs}
              value={activeTab}
              onChange={setActiveTab}
              ariaLabel="Zone records"
            />

            <div className="zone-tab-content">
              {activeTab === "meters" ? (
                <>
                  <div className="zone-tab-heading">
                    <div>
                      <h3>Meter List</h3>
                      <p>Meter status and latest reading.</p>
                    </div>
                    {meters && <span className="zone-record-count">{meters.totalCount} records</span>}
                  </div>
                  <label>
                    Search meters or customers
                    <input
                      type="search"
                      value={meterSearch}
                      onChange={(event) => {
                        setMeterSearch(event.target.value);
                        setMeterPage(1);
                      }}
                    />
                  </label>
                  {meterRequest.isLoading ? (
                    <p role="status">Loading meters…</p>
                  ) : meterRequest.error ? (
                    <div role="alert">
                      <p>{meterRequest.error}</p>
                      <button type="button" onClick={meterRequest.retry}>Try again</button>
                    </div>
                  ) : meters ? (
                    <>
                      <EnterpriseDataTable
                        data={meters.items}
                        columns={meterColumns}
                        getRowKey={(meter) => meter.id}
                        page={meterPage}
                        pageSize={PAGE_SIZE}
                        totalCount={meters.totalCount}
                        sortBy={meterSortBy}
                        sortDir={meterSortDir}
                        isLoading={meterRequest.isLoading}
                        onPageChange={setMeterPage}
                        onSortChange={(nextSortBy, nextSortDir) => {
                          setMeterSortBy(nextSortBy);
                          setMeterSortDir(nextSortDir);
                          setMeterPage(1);
                        }}
                      />
                    </>
                  ) : (
                    <p role="status">No meter data is available.</p>
                  )}
                </>
              ) : (
                <>
                  <div className="zone-tab-heading">
                    <div>
                      <h3>Assigned Users</h3>
                      <p>Administrators and consumers in this zone.</p>
                    </div>
                    {users && <span className="zone-record-count">{users.totalCount} records</span>}
                  </div>
                  <label>
                    Search users
                    <input
                      type="search"
                      value={userSearch}
                      onChange={(event) => {
                        setUserSearch(event.target.value);
                        setUserPage(1);
                      }}
                    />
                  </label>
                  {userRequest.isLoading ? (
                    <p role="status">Loading users…</p>
                  ) : userRequest.error ? (
                    <div role="alert">
                      <p>{userRequest.error}</p>
                      <button type="button" onClick={userRequest.retry}>Try again</button>
                    </div>
                  ) : users ? (
                    <EnterpriseDataTable
                      data={users.items}
                      columns={userColumns}
                      getRowKey={(user) => user.id}
                      page={userPage}
                      pageSize={PAGE_SIZE}
                      totalCount={users.totalCount}
                      sortBy={userSortBy}
                      sortDir={userSortDir}
                      isLoading={userRequest.isLoading}
                      onPageChange={setUserPage}
                      onSortChange={(nextSortBy, nextSortDir) => {
                        setUserSortBy(nextSortBy);
                        setUserSortDir(nextSortDir);
                        setUserPage(1);
                      }}
                    />
                  ) : (
                    <p role="status">No user data is available.</p>
                  )}
                </>
              )}
            </div>
          </section>
        </>
      )}
    </main>
  );
}
