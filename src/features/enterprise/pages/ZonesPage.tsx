import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog, useToast } from "../../../components/common";
import { validateConfirm, validatePassword } from "../../auth/utils/validators";
import PageHeader from "../../../shared/components/PageHeader";
import PasswordInputField from "../../../shared/components/PasswordInputField";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import ZoneLocationMap from "../components/ZoneLocationMap";
import { useApiRequest } from "../hooks/useApiRequest";
import {
  changeZoneStatus,
  createZone,
  extractApiValidation,
  formatZoneCoordinates,
  getZoneSummary,
  hasValidZoneCoordinates,
  parseZoneCoordinates,
  updateZone,
  type EnterpriseZoneItem,
} from "../services/enterpriseApi";
import { getZones } from "../services/zonesApi";
import type { ZoneDto, ZoneStatusFilter } from "../types/Enterprise";
import "./ZonesPage.css";

const PAGE_SIZE = 10;

interface ZoneFormState {
  name: string;
  location: string;
  pincode: string;
  latitude: string;
  longitude: string;
  description: string;
  adminFullName: string;
  adminEmail: string;
  adminPhone: string;
  adminPassword: string;
  adminConfirmPassword: string;
}

const initialFormState: ZoneFormState = {
  name: "",
  location: "",
  pincode: "",
  latitude: "",
  longitude: "",
  description: "",
  adminFullName: "",
  adminEmail: "",
  adminPhone: "",
  adminPassword: "",
  adminConfirmPassword: "",
};

interface DeactivationPromptState {
  zoneId: string;
  zoneName: string;
  targetStatus: "Active" | "Inactive";
  version: number;
  activeMeterCount: number;
  confirmationRequired: boolean;
}

export default function ZonesPage() {
  const { success: toastSuccess, error: toastError } = useToast();
  const [statusFilter, setStatusFilter] = useState<"" | ZoneStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("name");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");

  const [showForm, setShowForm] = useState(false);
  const [editingZone, setEditingZone] = useState<ZoneDto | null>(null);
  const [formState, setFormState] = useState<ZoneFormState>(initialFormState);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  const [statusPrompt, setStatusPrompt] = useState<DeactivationPromptState | null>(null);
  const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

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
  const summaryRequest = useApiRequest("zones-summary", (signal) =>
    getZoneSummary(signal),
  );

  const result = request.data;
  const summary = summaryRequest.data;

  const closeForm = useCallback(() => {
    if (isSaving) return;
    setShowForm(false);
    setEditingZone(null);
    setFieldErrors({});
    setFormError(null);
  }, [isSaving]);

  useEffect(() => {
    if (!showForm) return;
    function handleEscape(event: KeyboardEvent) {
      if (event.key === "Escape") closeForm();
    }
    document.addEventListener("keydown", handleEscape);
    return () => document.removeEventListener("keydown", handleEscape);
  }, [closeForm, showForm]);

  function openAddModal() {
    setEditingZone(null);
    setFormState(initialFormState);
    setFieldErrors({});
    setFormError(null);
    setShowForm(true);
  }

  const openEditModal = useCallback((zone: ZoneDto) => {
    const validCoords = hasValidZoneCoordinates(zone.latitude, zone.longitude);
    setEditingZone(zone);
    setFormState({
      name: zone.name,
      location: zone.location,
      pincode: zone.pincode,
      latitude: validCoords ? String(zone.latitude) : "",
      longitude: validCoords ? String(zone.longitude) : "",
      description: zone.description ?? "",
      adminFullName: "",
      adminEmail: "",
      adminPhone: "",
      adminPassword: "",
      adminConfirmPassword: "",
    });
    setFieldErrors({});
    setFormError(null);
    setShowForm(true);
  }, []);

  const initiateStatusChange = useCallback(
    async (zone: ZoneDto) => {
      if (isUpdatingStatus) return;
      const targetStatus = zone.status === 0 ? "Inactive" : "Active";
      if (targetStatus === "Active") {
        setStatusPrompt({
          zoneId: zone.id,
          zoneName: zone.name,
          targetStatus: "Active",
          version: zone.version,
          activeMeterCount: 0,
          confirmationRequired: false,
        });
        return;
      }

      setIsUpdatingStatus(true);
      try {
        const preview = await changeZoneStatus(zone.id, {
          status: "Inactive",
          version: zone.version,
          confirmDeactivation: false,
          expectedAffectedMeters: null,
        });
        const latestVersion = (preview.zone as EnterpriseZoneItem | null)?.version ?? zone.version;
        if (preview.statusChanged) {
          toastSuccess(`Zone "${zone.name}" deactivated.`);
          request.retry();
          summaryRequest.retry();
        } else {
          setStatusPrompt({
            zoneId: zone.id,
            zoneName: zone.name,
            targetStatus: "Inactive",
            version: latestVersion,
            activeMeterCount: preview.activeMeterCount,
            confirmationRequired: preview.confirmationRequired,
          });
        }
      } catch (err: unknown) {
        toastError(extractApiValidation(err).message);
      } finally {
        setIsUpdatingStatus(false);
      }
    },
    [isUpdatingStatus, request, summaryRequest, toastError, toastSuccess],
  );

  async function handleConfirmStatusToggle() {
    if (!statusPrompt || isUpdatingStatus) return;
    setIsUpdatingStatus(true);
    try {
      const res = await changeZoneStatus(statusPrompt.zoneId, {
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
        toastError("Active meter count changed; please confirm again.");
        return;
      }
      toastSuccess(`Zone "${statusPrompt.zoneName}" marked as ${statusPrompt.targetStatus}.`);
      setStatusPrompt(null);
      request.retry();
      summaryRequest.retry();
    } catch (err: unknown) {
      toastError(extractApiValidation(err).message);
    } finally {
      setIsUpdatingStatus(false);
    }
  }

  async function handleFormSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const nextErrors: Record<string, string> = {};
    if (formState.name.trim().length < 2) {
      nextErrors.name = "Zone name must be at least 2 characters.";
    }
    if (formState.location.trim().length < 2) {
      nextErrors.location = "Location must be at least 2 characters.";
    }
    if (!/^\d{6}$/.test(formState.pincode.trim())) {
      nextErrors.pincode = "Pincode must be a 6-digit number.";
    }
    const coords = parseZoneCoordinates(formState.latitude, formState.longitude, true);
    Object.assign(nextErrors, coords.fieldErrors);

    const hasAdminInput =
      Boolean(formState.adminFullName.trim()) ||
      Boolean(formState.adminEmail.trim()) ||
      Boolean(formState.adminPhone.trim()) ||
      Boolean(formState.adminPassword) ||
      Boolean(formState.adminConfirmPassword);

    if (!editingZone && hasAdminInput) {
      if (!formState.adminFullName.trim()) {
        nextErrors.adminFullName = "Admin full name is required when assigning a Zone Admin.";
      }
      if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(formState.adminEmail.trim())) {
        nextErrors.adminEmail = "Enter a valid Zone Admin email address.";
      }
      const pwdErr = validatePassword(formState.adminPassword);
      if (pwdErr) {
        nextErrors.adminPassword = pwdErr;
      }
      const confirmErr = validateConfirm(formState.adminPassword, formState.adminConfirmPassword);
      if (confirmErr) {
        nextErrors.adminConfirmPassword = confirmErr;
      }
    }

    if (Object.keys(nextErrors).length > 0) {
      setFieldErrors(nextErrors);
      setFormError("Please correct the highlighted fields.");
      return;
    }

    setIsSaving(true);
    setFieldErrors({});
    setFormError(null);
    try {
      if (editingZone) {
        await updateZone(editingZone.id, {
          name: formState.name.trim(),
          location: formState.location.trim(),
          pincode: formState.pincode.trim(),
          latitude: coords.latitude!,
          longitude: coords.longitude!,
          description: formState.description.trim() || null,
          version: editingZone.version,
        });
        toastSuccess(`Zone "${formState.name.trim()}" updated.`);
      } else {
        await createZone({
          name: formState.name.trim(),
          location: formState.location.trim(),
          pincode: formState.pincode.trim(),
          latitude: coords.latitude!,
          longitude: coords.longitude!,
          description: formState.description.trim() || null,
          admin: hasAdminInput
            ? {
                fullName: formState.adminFullName.trim(),
                email: formState.adminEmail.trim(),
                phoneNumber: formState.adminPhone.trim() || null,
                password: formState.adminPassword,
              }
            : null,
        });
        toastSuccess(`Zone "${formState.name.trim()}" created.`);
      }
      setShowForm(false);
      setEditingZone(null);
      request.retry();
      summaryRequest.retry();
    } catch (err: unknown) {
      const parsed = extractApiValidation(err);
      setFieldErrors(parsed.fieldErrors);
      setFormError(parsed.message);
      toastError(parsed.message);
    } finally {
      setIsSaving(false);
    }
  }

  const columns = useMemo<EnterpriseDataTableColumn<ZoneDto>[]>(
    () => [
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
      {
        key: "adminName",
        header: "Assigned Admin",
        render: (zone) => zone.adminName || "Unassigned",
      },
      {
        key: "totalMeters",
        header: "Total Meters",
        sortBy: "totalMeters",
        render: (zone) => zone.totalMeters.toLocaleString("en-IN"),
      },
      { key: "location", header: "Location", sortBy: "location" },
      {
        key: "latitude",
        id: "coordinates",
        header: "Coordinates",
        render: (zone) => {
          const text = formatZoneCoordinates(zone.latitude, zone.longitude);
          return hasValidZoneCoordinates(zone.latitude, zone.longitude) ? (
            <span className="zone-coords-text">{text}</span>
          ) : (
            <span className="zone-coords-missing">{text}</span>
          );
        },
      },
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
          <div className="zones-action-group">
            <Link
              to={`/enterprise/zones/${encodeURIComponent(zone.id)}`}
              className="zone-view-link"
            >
              Details
            </Link>
            <button
              type="button"
              className="zones-inline-btn"
              onClick={() => openEditModal(zone)}
            >
              Edit
            </button>
            <button
              type="button"
              className="zones-inline-btn"
              disabled={isUpdatingStatus}
              onClick={() => void initiateStatusChange(zone)}
            >
              {zone.status === 0 ? "Deactivate" : "Activate"}
            </button>
          </div>
        ),
      },
    ],
    [initiateStatusChange, isUpdatingStatus, openEditModal],
  );

  const previewCoords = parseZoneCoordinates(formState.latitude, formState.longitude, false);
  const pickerLatitude =
    Object.keys(previewCoords.fieldErrors).length === 0 ? previewCoords.latitude : null;
  const pickerLongitude =
    Object.keys(previewCoords.fieldErrors).length === 0 ? previewCoords.longitude : null;

  return (
    <main className="zones-page">
      <PageHeader
        title="Zone Management"
        subtitle="Administer operational zones, geographic coordinates, assigned administrators and meter distribution."
      />

      <section className="zones-stats" aria-label="Zone summary">
        <StatCard
          label="Total Zones"
          value={summary ? summary.totalZones : "…"}
          description="Across the enterprise"
          icon="🌐"
          accent="blue"
        />
        <StatCard
          label="Active Zones"
          value={summary ? summary.activeZones : "…"}
          description="Currently operational"
          icon="✓"
          accent="green"
        />
        <StatCard
          label="Inactive Zones"
          value={summary ? summary.inactiveZones : "…"}
          description="Currently deactivated"
          icon="○"
          accent="orange"
        />
        <StatCard
          label="Total Meters"
          value={summary ? summary.totalMeters.toLocaleString("en-IN") : "…"}
          description="Meters across all zones"
          icon="⚡"
          accent="blue"
        />
      </section>

      <section className="zones-table-panel" aria-label="Registered zones">
        <div className="zones-toolbar" role="region" aria-label="Zone table controls">
          <div className="zones-toolbar__filters">
            <div className="zones-search-box">
              <svg
                className="zones-search-box__icon"
                viewBox="0 0 20 20"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.75"
                aria-hidden="true"
              >
                <circle cx="9" cy="9" r="5.75" />
                <path d="M13.5 13.5 17 17" strokeLinecap="round" />
              </svg>
              <input
                type="search"
                className="zones-search-box__input"
                aria-label="Search zones by name, location or admin"
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value);
                  setPage(1);
                }}
                placeholder="Search zones by name, location or admin..."
              />
            </div>

            <label className="zones-filter">
              <span className="zones-filter__label">Status</span>
              <select
                aria-label="Filter zones by status"
                value={statusFilter}
                onChange={(event) => {
                  setStatusFilter(event.target.value as "" | ZoneStatusFilter);
                  setPage(1);
                }}
              >
                <option value="">All statuses</option>
                <option value="Active">Active</option>
                <option value="Inactive">Inactive</option>
              </select>
            </label>
          </div>

          <div className="zones-toolbar__actions">
            <button type="button" className="zones-add-button" onClick={openAddModal}>
              <span aria-hidden="true">＋</span> Add Zone
            </button>
          </div>
        </div>

        {request.isLoading ? (
          <div className="zones-state-box" role="status">
            <span>Loading zones…</span>
          </div>
        ) : request.error ? (
          <div className="zones-state-box zones-state-box--error" role="alert">
            <span>{request.error}</span>
            <button type="button" className="zones-inline-btn" onClick={request.retry}>
              Try again
            </button>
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
          <div className="zones-state-box" role="status">
            <span>No zone data is available.</span>
          </div>
        )}
      </section>

      {showForm && (
        <div
          className="zones-modal-overlay"
          onMouseDown={(event) => {
            if (event.target === event.currentTarget) closeForm();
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
                <h2 id="zones-modal-title">{editingZone ? "Edit Zone" : "Add New Zone"}</h2>
                <p>
                  {editingZone
                    ? "Update zone details and geographic coordinates."
                    : "Create a new operational zone with coordinates and optional Zone Admin account."}
                </p>
              </div>
              <button
                type="button"
                className="zones-close-button"
                onClick={closeForm}
                disabled={isSaving}
                aria-label="Close form"
              >
                ×
              </button>
            </div>
            <form onSubmit={handleFormSubmit} className="zones-form" noValidate>
              <label>
                Zone Name *
                <input
                  value={formState.name}
                  onChange={(e) => setFormState((s) => ({ ...s, name: e.target.value }))}
                  autoFocus
                />
                {fieldErrors.name && <span className="zones-field-error">{fieldErrors.name}</span>}
              </label>

              <label>
                Location *
                <input
                  value={formState.location}
                  onChange={(e) => setFormState((s) => ({ ...s, location: e.target.value }))}
                />
                {fieldErrors.location && (
                  <span className="zones-field-error">{fieldErrors.location}</span>
                )}
              </label>

              <label>
                Pincode *
                <input
                  value={formState.pincode}
                  maxLength={6}
                  inputMode="numeric"
                  placeholder="6-digit pincode"
                  onChange={(e) => setFormState((s) => ({ ...s, pincode: e.target.value }))}
                />
                {fieldErrors.pincode && (
                  <span className="zones-field-error">{fieldErrors.pincode}</span>
                )}
              </label>

              <label>
                Latitude * (-90 to 90)
                <input
                  type="text"
                  inputMode="decimal"
                  placeholder="e.g. 12.9141"
                  value={formState.latitude}
                  onChange={(e) => setFormState((s) => ({ ...s, latitude: e.target.value }))}
                />
                {fieldErrors.latitude && (
                  <span className="zones-field-error">{fieldErrors.latitude}</span>
                )}
              </label>

              <label>
                Longitude * (-180 to 180)
                <input
                  type="text"
                  inputMode="decimal"
                  placeholder="e.g. 74.8560"
                  value={formState.longitude}
                  onChange={(e) => setFormState((s) => ({ ...s, longitude: e.target.value }))}
                />
                {fieldErrors.longitude && (
                  <span className="zones-field-error">{fieldErrors.longitude}</span>
                )}
              </label>

              <div className="zones-form-full zones-map-picker">
                <div className="zones-map-picker__header">
                  <span>Select Location on Map</span>
                  <small>Click the map to populate Latitude &amp; Longitude, or type values above.</small>
                </div>
                <ZoneLocationMap
                  interactive
                  height={230}
                  latitude={pickerLatitude}
                  longitude={pickerLongitude}
                  label={formState.name.trim() || "Zone location"}
                  onSelectCoordinates={(lat, lng) => {
                    setFormState((s) => ({
                      ...s,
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
                  value={formState.description}
                  onChange={(e) => setFormState((s) => ({ ...s, description: e.target.value }))}
                />
              </label>

              {!editingZone && (
                <>
                  <div className="zones-form-full" style={{ marginTop: "6px" }}>
                    <strong>Optional: Assign New Zone Admin Account</strong>
                  </div>
                  <label>
                    Admin Full Name
                    <input
                      value={formState.adminFullName}
                      onChange={(e) =>
                        setFormState((s) => ({ ...s, adminFullName: e.target.value }))
                      }
                    />
                    {fieldErrors.adminFullName && (
                      <span className="zones-field-error">{fieldErrors.adminFullName}</span>
                    )}
                  </label>
                  <label>
                    Admin Email
                    <input
                      type="email"
                      value={formState.adminEmail}
                      onChange={(e) =>
                        setFormState((s) => ({ ...s, adminEmail: e.target.value }))
                      }
                    />
                    {fieldErrors.adminEmail && (
                      <span className="zones-field-error">{fieldErrors.adminEmail}</span>
                    )}
                  </label>
                  <label>
                    Admin Phone
                    <input
                      value={formState.adminPhone}
                      onChange={(e) =>
                        setFormState((s) => ({ ...s, adminPhone: e.target.value }))
                      }
                    />
                  </label>
                  <div className="zones-form-full">
                    <PasswordInputField
                      label="Admin Password"
                      showStrength
                      required={
                        Boolean(formState.adminFullName.trim()) ||
                        Boolean(formState.adminEmail.trim()) ||
                        Boolean(formState.adminPhone.trim())
                      }
                      value={formState.adminPassword}
                      disabled={isSaving}
                      error={fieldErrors.adminPassword}
                      onChange={(value) =>
                        setFormState((s) => ({ ...s, adminPassword: value }))
                      }
                    />
                  </div>
                  <div className="zones-form-full">
                    <PasswordInputField
                      label="Confirm Admin Password"
                      placeholder="Re-enter password"
                      required={
                        Boolean(formState.adminFullName.trim()) ||
                        Boolean(formState.adminEmail.trim()) ||
                        Boolean(formState.adminPhone.trim())
                      }
                      value={formState.adminConfirmPassword}
                      disabled={isSaving}
                      error={fieldErrors.adminConfirmPassword}
                      onChange={(value) =>
                        setFormState((s) => ({ ...s, adminConfirmPassword: value }))
                      }
                    />
                  </div>
                </>
              )}

              <div className="zones-form-actions">
                <button
                  type="button"
                  className="zones-cancel-button"
                  onClick={closeForm}
                  disabled={isSaving}
                >
                  Cancel
                </button>
                <button type="submit" className="zones-submit-button" disabled={isSaving}>
                  {isSaving ? "Saving…" : editingZone ? "Save Changes" : "Create Zone"}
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
            ? `Deactivate zone "${statusPrompt.zoneName}"?`
            : `Activate zone "${statusPrompt?.zoneName}"?`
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
        onConfirm={() => void handleConfirmStatusToggle()}
      />
    </main>
  );
}
