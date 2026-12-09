import { useState, type FormEvent } from "react";
import { Link, useParams } from "react-router-dom";
import { ConfirmDialog, useToast } from "../../../components/common";
import { validateConfirm, validatePassword } from "../../auth/utils/validators";
import AddCustomerDialog from "../../../shared/components/AddCustomerDialog";
import PageHeader from "../../../shared/components/PageHeader";
import PasswordInputField from "../../../shared/components/PasswordInputField";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import Tabs from "../../../shared/components/Tabs";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import ZoneLocationMap from "../components/ZoneLocationMap";
import { useApiRequest } from "../hooks/useApiRequest";
import {
  assignZoneAdmin,
  changeZoneStatus,
  extractApiValidation,
  formatZoneCoordinates,
  getActiveZoneAdmins,
  hasValidZoneCoordinates,
  parseZoneCoordinates,
  updateZone,
} from "../services/enterpriseApi";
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
import "./ZonesPage.css";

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
  {
    key: "meterNumber",
    header: "Meter",
    sortBy: "meterNumber",
    render: (meter) => (
      <Link to={`/enterprise/meters/${encodeURIComponent(meter.id)}`} className="zone-view-link">
        <strong>{meter.meterNumber}</strong>
      </Link>
    ),
  },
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
  const { zoneId = "" } = useParams();
  const { success: showSuccess, error: showError } = useToast();

  const [activeTab, setActiveTab] = useState<ZoneDetailTab>("meters");
  const [meterSearch, setMeterSearch] = useState("");
  const [meterPage, setMeterPage] = useState(1);
  const [meterSortBy, setMeterSortBy] = useState("meterNumber");
  const [meterSortDir, setMeterSortDir] = useState<"asc" | "desc">("asc");

  const [userSearch, setUserSearch] = useState("");
  const [userPage, setUserPage] = useState(1);
  const [userSortBy, setUserSortBy] = useState("name");
  const [userSortDir, setUserSortDir] = useState<"asc" | "desc">("asc");

  const [showEditModal, setShowEditModal] = useState(false);
  const [editForm, setEditForm] = useState({
    name: "",
    location: "",
    pincode: "",
    latitude: "",
    longitude: "",
    description: "",
  });
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  const [statusPrompt, setStatusPrompt] = useState<{
    targetStatus: "Active" | "Inactive";
    version: number;
    activeMeterCount: number;
  } | null>(null);
  const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

  const [showAddCustomer, setShowAddCustomer] = useState(false);
  const [showAssignAdminModal, setShowAssignAdminModal] = useState(false);
  const [assignMode, setAssignMode] = useState<"existing" | "new">("existing");
  const [selectedAdminUserId, setSelectedAdminUserId] = useState("");
  const [newAdminForm, setNewAdminForm] = useState({
    fullName: "",
    email: "",
    phoneNumber: "",
    password: "",
    confirmPassword: "",
  });
  const [assignAdminError, setAssignAdminError] = useState("");
  const [isAssigningAdmin, setIsAssigningAdmin] = useState(false);

  const zoneAdminsRequest = useApiRequest("enterprise-active-zone-admins", (signal) =>
    getActiveZoneAdmins(signal),
  );

  const zoneRequest = useApiRequest(`zone-details:${zoneId}`, (signal) =>
    getZone(zoneId, signal),
  );
  const meterRequest = useApiRequest(
    JSON.stringify(["zone-meters", zoneId, meterSearch, meterPage, meterSortBy, meterSortDir]),
    (signal) =>
      getMeters(
        {
          zoneId,
          page: meterPage,
          pageSize: PAGE_SIZE,
          search: meterSearch.trim() || undefined,
          sortBy: meterSortBy,
          sortDir: meterSortDir,
        },
        signal,
      ),
  );
  const userRequest = useApiRequest(
    JSON.stringify(["zone-users", zoneId, userSearch, userPage, userSortBy, userSortDir]),
    (signal) =>
      getUsers(
        {
          zoneId,
          page: userPage,
          pageSize: PAGE_SIZE,
          search: userSearch.trim() || undefined,
          sortBy: userSortBy,
          sortDir: userSortDir,
        },
        signal,
      ),
  );

  const zone = zoneRequest.data;
  const meters = meterRequest.data;
  const users = userRequest.data;

  function openEdit() {
    if (!zone) return;
    const validCoords = hasValidZoneCoordinates(zone.latitude, zone.longitude);
    setEditForm({
      name: zone.name,
      location: zone.location,
      pincode: zone.pincode,
      latitude: validCoords ? String(zone.latitude) : "",
      longitude: validCoords ? String(zone.longitude) : "",
      description: zone.description ?? "",
    });
    setFieldErrors({});
    setFormError(null);
    setShowEditModal(true);
  }

  function openAssignAdmin() {
    if (!zone) return;
    setAssignAdminError("");
    const admins = zoneAdminsRequest.data ?? [];
    setAssignMode(admins.length > 0 ? "existing" : "new");
    setSelectedAdminUserId(admins[0]?.id ?? "");
    setNewAdminForm({ fullName: "", email: "", phoneNumber: "", password: "", confirmPassword: "" });
    setShowAssignAdminModal(true);
  }

  async function handleAssignAdminSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!zone || isAssigningAdmin) return;
    setAssignAdminError("");

    let payload: {
      version: number;
      existingAdminUserId?: string;
      newAdmin?: { fullName: string; email: string; phoneNumber?: string; password?: string };
    };

    if (assignMode === "existing") {
      if (!selectedAdminUserId) {
        setAssignAdminError("Select an active Zone Admin account.");
        return;
      }
      payload = { version: zone.version, existingAdminUserId: selectedAdminUserId };
    } else {
      const fullName = newAdminForm.fullName.trim();
      const email = newAdminForm.email.trim();
      const phoneNumber = newAdminForm.phoneNumber.trim();
      if (fullName.length < 2) {
        setAssignAdminError("Admin full name must be at least 2 characters.");
        return;
      }
      if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
        setAssignAdminError("Enter a valid email address for the new Zone Admin.");
        return;
      }
      const passwordErr = validatePassword(newAdminForm.password);
      if (passwordErr) {
        setAssignAdminError(passwordErr);
        return;
      }
      const confirmErr = validateConfirm(newAdminForm.password, newAdminForm.confirmPassword);
      if (confirmErr) {
        setAssignAdminError(confirmErr);
        return;
      }
      payload = {
        version: zone.version,
        newAdmin: {
          fullName,
          email,
          phoneNumber: phoneNumber || undefined,
          password: newAdminForm.password,
        },
      };
    }

    setIsAssigningAdmin(true);
    try {
      await assignZoneAdmin(zone.id, payload);
      setShowAssignAdminModal(false);
      zoneRequest.retry();
      userRequest.retry();
      zoneAdminsRequest.retry();
      showSuccess(`Zone admin updated for "${zone.name}".`);
    } catch (err: unknown) {
      const message = extractApiValidation(err).message;
      setAssignAdminError(message);
      showError(message);
    } finally {
      setIsAssigningAdmin(false);
    }
  }

  async function handleEditSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!zone) return;

    const clientErrors: Record<string, string> = {};
    if (editForm.name.trim().length < 2) clientErrors.name = "Zone name must be at least 2 characters.";
    if (editForm.location.trim().length < 2) clientErrors.location = "Location must be at least 2 characters.";
    if (!/^\d{6}$/.test(editForm.pincode.trim())) clientErrors.pincode = "Pincode must be a 6-digit number.";

    const coords = parseZoneCoordinates(editForm.latitude, editForm.longitude, true);
    Object.assign(clientErrors, coords.fieldErrors);

    if (Object.keys(clientErrors).length > 0) {
      setFieldErrors(clientErrors);
      setFormError("Please fix the highlighted fields.");
      return;
    }

    setIsSaving(true);
    setFieldErrors({});
    setFormError(null);
    try {
      await updateZone(zone.id, {
        name: editForm.name.trim(),
        location: editForm.location.trim(),
        pincode: editForm.pincode.trim(),
        latitude: coords.latitude!,
        longitude: coords.longitude!,
        description: editForm.description.trim() || null,
        version: zone.version,
      });
      showSuccess(`Zone "${editForm.name.trim()}" updated.`);
      setShowEditModal(false);
      zoneRequest.retry();
    } catch (err: unknown) {
      const parsed = extractApiValidation(err);
      setFieldErrors(parsed.fieldErrors);
      setFormError(parsed.message);
      showError(parsed.message);
    } finally {
      setIsSaving(false);
    }
  }

  async function initiateStatusToggle() {
    if (!zone || isUpdatingStatus) return;
    const targetStatus = zone.status === 0 ? "Inactive" : "Active";
    if (targetStatus === "Active") {
      setStatusPrompt({ targetStatus: "Active", version: zone.version, activeMeterCount: 0 });
      return;
    }

    setIsUpdatingStatus(true);
    try {
      const preview = await changeZoneStatus(zone.id, {
        status: "Inactive",
        version: zone.version,
        confirmDeactivation: false,
      });
      if (preview.statusChanged) {
        showSuccess(`Zone "${zone.name}" deactivated.`);
        zoneRequest.retry();
        meterRequest.retry();
      } else {
        setStatusPrompt({
          targetStatus: "Inactive",
          version: preview.zone?.version ?? zone.version,
          activeMeterCount: preview.activeMeterCount,
        });
      }
    } catch (err: unknown) {
      showError(extractApiValidation(err).message);
    } finally {
      setIsUpdatingStatus(false);
    }
  }

  async function handleConfirmStatus() {
    if (!zone || !statusPrompt || isUpdatingStatus) return;
    setIsUpdatingStatus(true);
    try {
      const res = await changeZoneStatus(zone.id, {
        status: statusPrompt.targetStatus,
        version: statusPrompt.version,
        confirmDeactivation: statusPrompt.targetStatus === "Inactive",
        expectedAffectedMeters:
          statusPrompt.targetStatus === "Inactive" ? statusPrompt.activeMeterCount : null,
      });
      if (res.confirmationRequired && !res.statusChanged) {
        setStatusPrompt((prev) =>
          prev
            ? {
                ...prev,
                version: res.zone?.version ?? prev.version,
                activeMeterCount: res.activeMeterCount,
              }
            : null,
        );
        showError("Active meter count changed; please confirm again.");
        return;
      }
      showSuccess(`Zone "${zone.name}" marked as ${statusPrompt.targetStatus}.`);
      setStatusPrompt(null);
      zoneRequest.retry();
      meterRequest.retry();
    } catch (err: unknown) {
      showError(extractApiValidation(err).message);
    } finally {
      setIsUpdatingStatus(false);
    }
  }

  const hasCoords = Boolean(zone && hasValidZoneCoordinates(zone.latitude, zone.longitude));
  const previewEditCoords = parseZoneCoordinates(editForm.latitude, editForm.longitude, false);
  const editPickerLatitude =
    Object.keys(previewEditCoords.fieldErrors).length === 0 ? previewEditCoords.latitude : null;
  const editPickerLongitude =
    Object.keys(previewEditCoords.fieldErrors).length === 0 ? previewEditCoords.longitude : null;

  return (
    <main className="zone-details-page">
      <div className="zone-breadcrumb">
        <Link to="/enterprise/zones">Zone Management</Link>
        <span>/</span>
        <span>{zone?.name ?? "Zone"}</span>
      </div>

      {zoneRequest.isLoading ? (
        <p role="status">Loading zone details…</p>
      ) : zoneRequest.error ? (
        <div role="alert">
          <p>{zoneRequest.error}</p>
          <button type="button" onClick={zoneRequest.retry}>Try again</button>
        </div>
      ) : zone && (
        <>
          <PageHeader
            title={`${zone.name} Zone`}
            subtitle="Zone overview, coordinates, assigned meters and zone users."
            actions={
              <div className="zones-action-group">
                {zone.status === 0 && (
                  <button
                    type="button"
                    className="zones-inline-btn"
                    onClick={() => setShowAddCustomer(true)}
                  >
                    + Add Customer
                  </button>
                )}
                <button type="button" className="zones-inline-btn" onClick={openAssignAdmin}>
                  {zone.adminName ? "Reassign Admin" : "Assign Admin"}
                </button>
                <button type="button" className="zones-inline-btn" onClick={openEdit}>
                  Edit Zone
                </button>
                <button
                  type="button"
                  className="zones-inline-btn"
                  disabled={isUpdatingStatus}
                  onClick={() => void initiateStatusToggle()}
                >
                  {zone.status === 0 ? "Deactivate" : "Activate"}
                </button>
                <Link to="/enterprise/zones" className="zone-back-button">
                  ← All Zones
                </Link>
              </div>
            }
          />

          <section className="zone-overview-card">
            <div className="zone-overview-main">
              <div className="zone-overview-icon">📍</div>
              <div>
                <span className="zone-overview-label">OPERATIONAL ZONE</span>
                <h2>{zone.name}</h2>
                <p>{zone.location}</p>
                {zone.description && <p style={{ marginTop: "4px" }}>{zone.description}</p>}
              </div>
            </div>

            <StatusBadge
              label={zone.status === 0 ? "Active" : "Inactive"}
              tone={zone.status === 0 ? "active" : "inactive"}
            />

            <div className="zone-overview-meta">
              <div>
                <span>Zone ID</span>
                <strong>{zone.id}</strong>
              </div>
              <div>
                <span>Assigned Admin</span>
                <strong>{zone.adminName || "Not assigned"}</strong>
              </div>
              <div>
                <span>Pincode</span>
                <strong>{zone.pincode}</strong>
              </div>
              <div>
                <span>Coordinates (Lat, Lng)</span>
                {hasCoords ? (
                  <strong>
                    {formatZoneCoordinates(zone.latitude, zone.longitude)}
                  </strong>
                ) : (
                  <div className="zones-action-group">
                    <strong className="zone-coords-missing">Location not added</strong>
                    <button type="button" className="zones-inline-btn" onClick={openEdit}>
                      Add coordinates
                    </button>
                  </div>
                )}
              </div>
            </div>

            <div className="zone-overview-map">
              {hasCoords ? (
                <ZoneLocationMap
                  interactive={false}
                  height={210}
                  latitude={zone.latitude}
                  longitude={zone.longitude}
                  label={zone.name}
                />
              ) : (
                <div className="zone-overview-map__empty">
                  <span>Location not added</span>
                  <button type="button" className="zones-inline-btn" onClick={openEdit}>
                    Select on map
                  </button>
                </div>
              )}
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
              label="Zone Users"
              value={users ? users.totalCount.toLocaleString("en-IN") : "…"}
              description="Customers and zone admin"
              icon="👥"
              accent="green"
            />
          </section>

          <section className="zone-details-panel">
            <Tabs
              items={[
                { value: "meters" as const, label: `Meters (${meters?.totalCount ?? zone.totalMeters})` },
                { value: "users" as const, label: `Users & Customers (${users?.totalCount ?? "…"})` },
              ]}
              value={activeTab}
              onChange={setActiveTab}
              ariaLabel="Zone inventory sections"
            />

            <div className="zone-tab-body">
              {activeTab === "meters" ? (
                <>
                  <div className="zone-tab-heading">
                    <div>
                      <h3>Zone Meters</h3>
                      <p>Smart meters assigned to this zone.</p>
                    </div>
                    {meters && <span className="zone-record-count">{meters.totalCount} records</span>}
                  </div>
                  <label>
                    Search meters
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
                  ) : (
                    <p role="status">No meter data is available.</p>
                  )}
                </>
              ) : (
                <>
                  <div className="zone-tab-heading">
                    <div>
                      <h3>Assigned Users & Customers</h3>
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

          {showEditModal && (
            <div
              className="zones-modal-overlay"
              onMouseDown={(event) => {
                if (event.target === event.currentTarget && !isSaving) setShowEditModal(false);
              }}
            >
              <section className="zones-modal" role="dialog" aria-modal="true" aria-labelledby="zone-edit-title">
                <div className="zones-form-heading">
                  <div>
                    <h2 id="zone-edit-title">Edit Zone</h2>
                    <p>Update zone properties and coordinates.</p>
                  </div>
                  <button
                    type="button"
                    className="zones-close-button"
                    onClick={() => setShowEditModal(false)}
                    disabled={isSaving}
                    aria-label="Close"
                  >
                    ×
                  </button>
                </div>
                <form onSubmit={handleEditSubmit} className="zones-form" noValidate>
                  <label>
                    Zone Name *
                    <input
                      value={editForm.name}
                      onChange={(e) => setEditForm((f) => ({ ...f, name: e.target.value }))}
                    />
                    {fieldErrors.name && <span className="zones-field-error">{fieldErrors.name}</span>}
                  </label>
                  <label>
                    Location *
                    <input
                      value={editForm.location}
                      onChange={(e) => setEditForm((f) => ({ ...f, location: e.target.value }))}
                    />
                    {fieldErrors.location && <span className="zones-field-error">{fieldErrors.location}</span>}
                  </label>
                  <label>
                    Pincode *
                    <input
                      value={editForm.pincode}
                      maxLength={6}
                      onChange={(e) => setEditForm((f) => ({ ...f, pincode: e.target.value }))}
                    />
                    {fieldErrors.pincode && <span className="zones-field-error">{fieldErrors.pincode}</span>}
                  </label>
                  <label>
                    Latitude * (-90 to 90)
                    <input
                      value={editForm.latitude}
                      onChange={(e) => setEditForm((f) => ({ ...f, latitude: e.target.value }))}
                    />
                    {fieldErrors.latitude && <span className="zones-field-error">{fieldErrors.latitude}</span>}
                  </label>
                  <label>
                    Longitude * (-180 to 180)
                    <input
                      value={editForm.longitude}
                      onChange={(e) => setEditForm((f) => ({ ...f, longitude: e.target.value }))}
                    />
                    {fieldErrors.longitude && <span className="zones-field-error">{fieldErrors.longitude}</span>}
                  </label>
                  <div className="zones-form-full zones-map-picker">
                    <div className="zones-map-picker__header">
                      <span>Select Location on Map</span>
                      <small>Click the map to update Latitude &amp; Longitude, or enter values above.</small>
                    </div>
                    <ZoneLocationMap
                      interactive
                      height={230}
                      latitude={editPickerLatitude}
                      longitude={editPickerLongitude}
                      label={editForm.name.trim() || zone.name}
                      onSelectCoordinates={(lat, lng) => {
                        setEditForm((f) => ({
                          ...f,
                          latitude: String(lat),
                          longitude: String(lng),
                        }));
                        setFieldErrors((prev) => {
                          if (!prev.latitude && !prev.longitude) return prev;
                          const next = { ...prev };
                          delete next.latitude;
                          delete next.longitude;
                          return next;
                        });
                      }}
                    />
                  </div>
                  <label className="zones-form-full">
                    Description
                    <input
                      value={editForm.description}
                      onChange={(e) => setEditForm((f) => ({ ...f, description: e.target.value }))}
                    />
                  </label>
                  <div className="zones-form-actions">
                    <button
                      type="button"
                      className="zones-cancel-button"
                      disabled={isSaving}
                      onClick={() => setShowEditModal(false)}
                    >
                      Cancel
                    </button>
                    <button type="submit" className="zones-submit-button" disabled={isSaving}>
                      {isSaving ? "Saving…" : "Save Changes"}
                    </button>
                  </div>
                  {formError && (
                    <p className="zones-form-error zones-form-full" role="alert">
                      {formError}
                    </p>
                  )}
                </form>
              </section>
            </div>
          )}

          <ConfirmDialog
            isOpen={Boolean(statusPrompt)}
            title={
              statusPrompt?.targetStatus === "Inactive"
                ? `Deactivate zone "${zone.name}"?`
                : `Activate zone "${zone.name}"?`
            }
            message={
              statusPrompt?.targetStatus === "Inactive"
                ? `Deactivating this zone will also deactivate ${statusPrompt.activeMeterCount} active meter(s).`
                : "Activating this zone restores it to operational status."
            }
            confirmText={statusPrompt?.targetStatus === "Inactive" ? "Deactivate" : "Activate"}
            loading={isUpdatingStatus}
            onCancel={() => {
              if (!isUpdatingStatus) setStatusPrompt(null);
            }}
            onConfirm={() => void handleConfirmStatus()}
          />

          {showAssignAdminModal && (
            <div
              className="zones-modal-overlay"
              onMouseDown={(event) => {
                if (event.target === event.currentTarget && !isAssigningAdmin) {
                  setShowAssignAdminModal(false);
                }
              }}
            >
              <section
                className="zones-modal"
                role="dialog"
                aria-modal="true"
                aria-labelledby="assign-admin-title"
              >
                <div className="zones-form-heading">
                  <div>
                    <h2 id="assign-admin-title">Assign Zone Administrator</h2>
                    <p>Assign an existing active Zone Admin or create a new Zone Admin for {zone.name}.</p>
                  </div>
                  <button
                    type="button"
                    className="zones-close-button"
                    onClick={() => setShowAssignAdminModal(false)}
                    disabled={isAssigningAdmin}
                    aria-label="Close"
                  >
                    ×
                  </button>
                </div>

                <form onSubmit={(e) => void handleAssignAdminSubmit(e)} className="zones-form" noValidate>
                  <div className="zones-form-full zones-action-group">
                    <label>
                      <input
                        type="radio"
                        name="assign-admin-mode"
                        checked={assignMode === "existing"}
                        onChange={() => {
                          setAssignMode("existing");
                          setAssignAdminError("");
                        }}
                      />{" "}
                      Existing Zone Admin
                    </label>
                    <label>
                      <input
                        type="radio"
                        name="assign-admin-mode"
                        checked={assignMode === "new"}
                        onChange={() => {
                          setAssignMode("new");
                          setAssignAdminError("");
                        }}
                      />{" "}
                      Create New Zone Admin
                    </label>
                  </div>

                  {assignMode === "existing" ? (
                    <label className="zones-form-full">
                      Select Zone Admin *
                      <select
                        value={selectedAdminUserId}
                        onChange={(e) => setSelectedAdminUserId(e.target.value)}
                      >
                        <option value="">Choose a Zone Admin…</option>
                        {(zoneAdminsRequest.data ?? []).map((admin) => (
                          <option key={admin.id} value={admin.id}>
                            {admin.name} ({admin.email})
                            {admin.zoneName ? ` — ${admin.zoneName}` : ""}
                          </option>
                        ))}
                      </select>
                    </label>
                  ) : (
                    <>
                      <label>
                        Full Name *
                        <input
                          value={newAdminForm.fullName}
                          onChange={(e) =>
                            setNewAdminForm((prev) => ({ ...prev, fullName: e.target.value }))
                          }
                        />
                      </label>
                      <label>
                        Email Address *
                        <input
                          type="email"
                          value={newAdminForm.email}
                          onChange={(e) =>
                            setNewAdminForm((prev) => ({ ...prev, email: e.target.value }))
                          }
                        />
                      </label>
                      <label className="zones-form-full">
                        Phone Number
                        <input
                          value={newAdminForm.phoneNumber}
                          onChange={(e) =>
                            setNewAdminForm((prev) => ({ ...prev, phoneNumber: e.target.value }))
                          }
                        />
                      </label>
                      <div className="zones-form-full">
                        <PasswordInputField
                          label="Password"
                          required
                          showStrength
                          value={newAdminForm.password}
                          disabled={isAssigningAdmin}
                          onChange={(value) =>
                            setNewAdminForm((prev) => ({ ...prev, password: value }))
                          }
                        />
                      </div>
                      <div className="zones-form-full">
                        <PasswordInputField
                          label="Confirm Password"
                          required
                          placeholder="Re-enter password"
                          value={newAdminForm.confirmPassword}
                          disabled={isAssigningAdmin}
                          onChange={(value) =>
                            setNewAdminForm((prev) => ({ ...prev, confirmPassword: value }))
                          }
                        />
                      </div>
                    </>
                  )}

                  {assignAdminError && (
                    <p className="zones-form-error zones-form-full" role="alert">
                      {assignAdminError}
                    </p>
                  )}

                  <div className="zones-form-actions">
                    <button
                      type="button"
                      className="zones-cancel-button"
                      disabled={isAssigningAdmin}
                      onClick={() => setShowAssignAdminModal(false)}
                    >
                      Cancel
                    </button>
                    <button type="submit" className="zones-submit-button" disabled={isAssigningAdmin}>
                      {isAssigningAdmin ? "Assigning…" : "Save Admin Assignment"}
                    </button>
                  </div>
                </form>
              </section>
            </div>
          )}

          <AddCustomerDialog
            isOpen={showAddCustomer}
            fixedZoneId={zone.id}
            fixedZoneName={zone.name}
            onClose={() => setShowAddCustomer(false)}
            onCreated={() => {
              setShowAddCustomer(false);
              setActiveTab("users");
              zoneRequest.retry();
              userRequest.retry();
              meterRequest.retry();
            }}
          />
        </>
      )}
    </main>
  );
}
