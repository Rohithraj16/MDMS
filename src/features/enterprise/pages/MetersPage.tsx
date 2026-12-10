import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog, useToast } from "../../../components/common";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import Modal from "../../../shared/pages/Modal";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getEnterpriseDashboard } from "../services/dashboardApi";
import {
  createMeter,
  exportEnterpriseMetersCsv,
  extractApiValidation,
  getActiveCustomers,
  getMeterById,
  getMeterSummary,
  updateMeter,
  updateMeterStatus,
  type CustomerOptionItem,
  type MeterStatusValue,
  type TariffCategoryValue,
} from "../services/enterpriseApi";
import { getMeters } from "../services/metersApi";
import { getZones } from "../services/zonesApi";
import type {
  MeterListItemDto,
  MeterStatus,
  MeterStatusFilter,
  ZoneDto,
} from "../types/Enterprise";
import "./MetersPage.css";
import "./ZonesPage.css";

const PAGE_SIZE = 10;

const meterStatusLabel: Record<MeterStatus, MeterStatusValue> = {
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

interface MeterFormState {
  meterNumber: string;
  zoneId: string;
  customerId: string;
  tariffCategory: TariffCategoryValue;
  status: MeterStatusValue;
  lastReading: string;
}

const initialMeterForm: MeterFormState = {
  meterNumber: "",
  zoneId: "",
  customerId: "",
  tariffCategory: "Residential",
  status: "Active",
  lastReading: "0",
};

export default function MetersPage() {
  const { success: showSuccess, error: showError } = useToast();
  const [zoneId, setZoneId] = useState("");
  const [status, setStatus] = useState<"" | MeterStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("meterNumber");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");

  const [showForm, setShowForm] = useState(false);
  const [editingMeterId, setEditingMeterId] = useState<string | null>(null);
  const [editingOriginalCustomerId, setEditingOriginalCustomerId] = useState<string | null>(null);
  const [isLoadingDetails, setIsLoadingDetails] = useState(false);
  const [formState, setFormState] = useState<MeterFormState>(initialMeterForm);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  const [customersState, setCustomersState] = useState<{
    key: string;
    items: CustomerOptionItem[];
  }>({ key: "", items: [] });

  const customersKey = showForm ? (formState.zoneId || "all") : "";
  const customers = customersState.key === customersKey ? customersState.items : [];
  const isLoadingCustomers = showForm && customersState.key !== customersKey;
  const selectedCustomer = customers.find((c) => c.id === formState.customerId) ?? null;
  const isSelectedCustomerAtLimit = Boolean(
    selectedCustomer &&
      (selectedCustomer.meterCount ?? 0) >= 2 &&
      formState.customerId !== editingOriginalCustomerId,
  );

  const [statusTarget, setStatusTarget] = useState<MeterListItemDto | null>(null);
  const [deactivationReason, setDeactivationReason] = useState("");
  const [statusModalError, setStatusModalError] = useState("");
  const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);
  const [isExporting, setIsExporting] = useState(false);

  const zonesRequest = useApiRequest("meter-zone-options", (signal) =>
    getZones({ page: 1, pageSize: 100, sortBy: "name", sortDir: "asc" }, signal),
  );
  const dashboardRequest = useApiRequest("meter-zone-consumption", (signal) =>
    getEnterpriseDashboard("month", signal),
  );
  const summaryRequest = useApiRequest(
    `meter-summary:${zoneId || "all"}`,
    (signal) => getMeterSummary(zoneId || undefined, signal),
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
  const summary = summaryRequest.data;
  const zones = zonesRequest.data?.items ?? [];
  const zoneConsumption = dashboardRequest.data?.consumptionPerZone ?? [];

  useEffect(() => {
    if (!showForm) return;
    const controller = new AbortController();
    getActiveCustomers(formState.zoneId || undefined, controller.signal)
      .then((items) => {
        if (!controller.signal.aborted) {
          setCustomersState({ key: customersKey, items });
          setFormState((prev) => ({
            ...prev,
            customerId: items.some((c) => c.id === prev.customerId)
              ? prev.customerId
              : (items[0]?.id ?? ""),
          }));
        }
      })
      .catch((err: unknown) => {
        if (!controller.signal.aborted) {
          setCustomersState((prev) => ({ key: customersKey, items: prev.items }));
          setFormError(extractApiValidation(err).message);
        }
      });
    return () => controller.abort();
  }, [customersKey, formState.zoneId, showForm]);

  const closeForm = useCallback(() => {
    if (isSaving) return;
    setShowForm(false);
    setEditingMeterId(null);
    setEditingOriginalCustomerId(null);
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
    setEditingMeterId(null);
    setEditingOriginalCustomerId(null);
    setIsLoadingDetails(false);
    setFormState({
      ...initialMeterForm,
      zoneId: zoneId || (zones[0]?.id ?? ""),
    });
    setFieldErrors({});
    setFormError(null);
    setShowForm(true);
  }

  const openEditModal = useCallback(
    async (meter: MeterListItemDto) => {
      setEditingMeterId(meter.id);
      setFieldErrors({});
      setFormError(null);
      setFormState({
        meterNumber: meter.meterNumber,
        zoneId: meter.zoneId,
        customerId: "",
        tariffCategory: "Residential",
        status: meterStatusLabel[meter.status],
        lastReading: String(meter.lastReading),
      });
      setShowForm(true);
      setIsLoadingDetails(true);
      try {
        const details = await getMeterById(meter.id);
        setEditingOriginalCustomerId(details.ownerUserId ?? null);
        setFormState({
          meterNumber: details.meterNumber,
          zoneId: details.zoneId,
          customerId: details.ownerUserId ?? "",
          tariffCategory: details.tariffCategory,
          status: details.status,
          lastReading: String(details.lastReading),
        });
      } catch (err: unknown) {
        const parsed = extractApiValidation(err);
        setFormError(parsed.message);
        showError(parsed.message);
      } finally {
        setIsLoadingDetails(false);
      }
    },
    [showError],
  );

  async function handleFormSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const nextErrors: Record<string, string> = {};
    if (formState.meterNumber.trim().length < 3) {
      nextErrors.meterNumber = "Meter ID must be at least 3 characters.";
    }
    if (!formState.zoneId) {
      nextErrors.zoneId = "Please select a zone.";
    }
    if (!formState.customerId) {
      nextErrors.customerId = "Please select an active customer in the selected zone.";
    } else if (isSelectedCustomerAtLimit) {
      nextErrors.customerId =
        "This customer already has 2 of 2 meters assigned. An End User cannot exceed 2 meters.";
    }
    if (!editingMeterId) {
      const reading = Number(formState.lastReading);
      if (Number.isNaN(reading) || reading < 0) {
        nextErrors.lastReading = "Initial reading must be 0 or greater.";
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
      if (editingMeterId) {
        await updateMeter(editingMeterId, {
          meterNumber: formState.meterNumber.trim(),
          zoneId: formState.zoneId,
          customerId: formState.customerId,
          tariffCategory: formState.tariffCategory,
          status: formState.status,
        });
        showSuccess(`Meter "${formState.meterNumber.trim()}" updated.`);
      } else {
        await createMeter({
          meterNumber: formState.meterNumber.trim(),
          zoneId: formState.zoneId,
          customerId: formState.customerId,
          tariffCategory: formState.tariffCategory,
          status: formState.status,
          lastReading: Number(formState.lastReading) || 0,
        });
        showSuccess(`Meter "${formState.meterNumber.trim()}" created.`);
      }
      setShowForm(false);
      setEditingMeterId(null);
      metersRequest.retry();
      summaryRequest.retry();
    } catch (err: unknown) {
      const parsed = extractApiValidation(err);
      setFieldErrors(parsed.fieldErrors);
      setFormError(parsed.message);
      showError(parsed.message);
    } finally {
      setIsSaving(false);
    }
  }

  async function handleConfirmStatusToggle() {
    if (!statusTarget || isUpdatingStatus) return;
    const isDeactivating = statusTarget.status === 0;
    const nextStatus: MeterStatusValue = isDeactivating ? "Inactive" : "Active";
    if (isDeactivating && deactivationReason.trim().length < 3) {
      setStatusModalError("Please provide a deactivation reason (at least 3 characters).");
      return;
    }
    setStatusModalError("");
    setIsUpdatingStatus(true);
    try {
      await updateMeterStatus(
        statusTarget.id,
        nextStatus,
        isDeactivating ? deactivationReason.trim() : undefined,
      );
      showSuccess(`Meter "${statusTarget.meterNumber}" marked as ${nextStatus}.`);
      setStatusTarget(null);
      setDeactivationReason("");
      metersRequest.retry();
      summaryRequest.retry();
    } catch (err: unknown) {
      const msg = extractApiValidation(err).message;
      setStatusModalError(msg);
      showError(msg);
    } finally {
      setIsUpdatingStatus(false);
    }
  }

  async function handleExportCsv() {
    setIsExporting(true);
    try {
      const filename = await exportEnterpriseMetersCsv({
        zoneId: zoneId || undefined,
        status: status || undefined,
        search,
        sortBy,
        sortDir,
      });
      showSuccess(`Exported ${filename}.`);
    } catch (err: unknown) {
      showError(extractApiValidation(err).message);
    } finally {
      setIsExporting(false);
    }
  }

  const columns = useMemo<EnterpriseDataTableColumn<MeterListItemDto>[]>(
    () => [
      {
        key: "meterNumber",
        header: "Meter",
        sortBy: "meterNumber",
        width: "145px",
        render: (meter) => (
          <Link to={`/enterprise/meters/${encodeURIComponent(meter.id)}`} className="zone-view-link">
            <strong className="meter-id">{meter.meterNumber}</strong>
          </Link>
        ),
      },
      { key: "ownerName", header: "Consumer", sortBy: "ownerName", width: "175px" },
      { key: "zoneName", header: "Zone", sortBy: "zoneName", width: "130px" },
      {
        key: "lastReading",
        header: "Reading (kWh)",
        sortBy: "lastReading",
        width: "135px",
        align: "right",
        className: "num-col",
        render: (meter) => `${meter.lastReading.toLocaleString("en-IN")} kWh`,
      },
      {
        key: "status",
        header: "Status",
        sortBy: "status",
        width: "110px",
        render: (meter) => (
          <StatusBadge
            label={meterStatusLabel[meter.status]}
            tone={meterStatusTone[meter.status]}
          />
        ),
      },
      {
        key: "id",
        id: "actions",
        header: "Action",
        width: "175px",
        className: "actions-col",
        render: (meter) => (
          <div className="zones-action-group">
            <button
              type="button"
              className="zones-inline-btn"
              onClick={() => void openEditModal(meter)}
            >
              Edit
            </button>
            {meter.status !== 3 && (
              <button
                type="button"
                className="zones-inline-btn"
                onClick={() => {
                  setDeactivationReason("");
                  setStatusModalError("");
                  setStatusTarget(meter);
                }}
              >
                {meter.status === 0 ? "Deactivate" : "Activate"}
              </button>
            )}
          </div>
        ),
      },
    ],
    [openEditModal],
  );

  return (
    <main className="meters-page">
      <PageHeader
        title="Enterprise Meter Management"
        subtitle="Monitor, register, edit and export smart meters across all zones."
        actions={
          <div className="zones-action-group">
            <button
              type="button"
              className="zones-inline-btn"
              disabled={isExporting}
              onClick={() => void handleExportCsv()}
            >
              {isExporting ? "Exporting…" : "Export CSV"}
            </button>
            <button type="button" className="zones-add-button" onClick={openAddModal}>
              <span>＋</span> Add New Meter
            </button>
          </div>
        }
      />

      <section className="meters-stats">
        <StatCard
          label="Total Meters"
          value={summary ? summary.total.toLocaleString("en-IN") : (meters?.totalCount.toLocaleString("en-IN") ?? "…")}
          description="Matching current zone filter"
          icon="⚡"
          accent="blue"
        />
        <StatCard
          label="Active Meters"
          value={summary ? summary.active.toLocaleString("en-IN") : "…"}
          description="Operational"
          icon="✓"
          accent="green"
        />
        <StatCard
          label="Inactive"
          value={summary ? summary.inactive.toLocaleString("en-IN") : "…"}
          description="Temporarily disabled"
          icon="○"
          accent="orange"
        />
        <StatCard
          label="Faulty"
          value={summary ? summary.faulty.toLocaleString("en-IN") : "…"}
          description="Needs attention"
          icon="⚠"
          accent="red"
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
          <AnalyticsBarChart
            title="Month-to-date consumption by zone"
            labels={zoneConsumption.map((zone) => zone.zoneName)}
            datasets={[
              {
                label: "Zone total",
                values: zoneConsumption.map((zone) => zone.totalConsumptionKwh),
                color: "#2563eb",
              },
            ]}
            unit="kWh"
            xAxisLabel="Zone"
          />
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
              {zones.map((zone: ZoneDto) => (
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

      {showForm && (
        <div
          className="zones-modal-overlay"
          onMouseDown={(event) => {
            if (event.target === event.currentTarget) closeForm();
          }}
        >
          <section className="zones-modal" role="dialog" aria-modal="true" aria-labelledby="meter-modal-title">
            <div className="zones-form-heading">
              <div>
                <h2 id="meter-modal-title">{editingMeterId ? "Edit Meter" : "Add New Meter"}</h2>
                <p>
                  {editingMeterId
                    ? "Update meter number, customer ownership, tariff or operational status."
                    : "Register a smart meter for an active customer in an active zone."}
                </p>
              </div>
              <button
                type="button"
                className="zones-close-button"
                onClick={closeForm}
                disabled={isSaving}
                aria-label="Close"
              >
                ×
              </button>
            </div>

            {isLoadingDetails ? (
              <div className="zones-state-box" role="status">Loading meter details…</div>
            ) : (
              <form onSubmit={handleFormSubmit} className="zones-form" noValidate>
                <label>
                  Meter ID *
                  <input
                    value={formState.meterNumber}
                    onChange={(e) => setFormState((s) => ({ ...s, meterNumber: e.target.value }))}
                    placeholder="MTR-2001"
                    autoFocus
                  />
                  {fieldErrors.meterNumber && (
                    <span className="zones-field-error">{fieldErrors.meterNumber}</span>
                  )}
                </label>

                <label>
                  Zone *
                  <select
                    value={formState.zoneId}
                    onChange={(e) => setFormState((s) => ({ ...s, zoneId: e.target.value }))}
                  >
                    <option value="">Select zone</option>
                    {zones.map((z) => (
                      <option key={z.id} value={z.id}>
                        {z.name}
                      </option>
                    ))}
                  </select>
                  {fieldErrors.zoneId && (
                    <span className="zones-field-error">{fieldErrors.zoneId}</span>
                  )}
                </label>

                <label className="zones-form-full">
                  Customer *
                  <select
                    value={formState.customerId}
                    onChange={(e) => setFormState((s) => ({ ...s, customerId: e.target.value }))}
                    disabled={isLoadingCustomers || customers.length === 0}
                  >
                    <option value="">
                      {isLoadingCustomers
                        ? "Loading customers…"
                        : customers.length === 0
                          ? "No active customers in selected zone"
                          : "Select customer"}
                    </option>
                    {customers.map((customer) => (
                      <option key={customer.id} value={customer.id}>
                        {customer.name} ({customer.meterCount ?? 0} of 2 meters assigned) — {customer.email}
                      </option>
                    ))}
                  </select>
                  {selectedCustomer && (
                    <span className={isSelectedCustomerAtLimit ? "zones-field-error" : "zones-field-hint"}>
                      {isSelectedCustomerAtLimit
                        ? `Limit reached: ${selectedCustomer.meterCount ?? 0} of 2 meters assigned. Select another customer.`
                        : `Customer meter quota: ${selectedCustomer.meterCount ?? 0} of 2 meters assigned.`}
                    </span>
                  )}
                  {fieldErrors.customerId && (
                    <span className="zones-field-error">{fieldErrors.customerId}</span>
                  )}
                </label>

                <label>
                  Tariff Category *
                  <select
                    value={formState.tariffCategory}
                    onChange={(e) =>
                      setFormState((s) => ({
                        ...s,
                        tariffCategory: e.target.value as TariffCategoryValue,
                      }))
                    }
                  >
                    <option value="Residential">Residential</option>
                    <option value="Commercial">Commercial</option>
                    <option value="Industrial">Industrial</option>
                    <option value="Agricultural">Agricultural</option>
                  </select>
                </label>

                <label>
                  Status *
                  <select
                    value={formState.status}
                    onChange={(e) =>
                      setFormState((s) => ({ ...s, status: e.target.value as MeterStatusValue }))
                    }
                  >
                    <option value="Active">Active</option>
                    <option value="Inactive">Inactive</option>
                    <option value="Faulty">Faulty</option>
                    <option value="Retired">Retired</option>
                  </select>
                </label>

                {!editingMeterId && (
                  <label>
                    Initial Reading (kWh)
                    <input
                      type="number"
                      min="0"
                      step="0.001"
                      value={formState.lastReading}
                      onChange={(e) => setFormState((s) => ({ ...s, lastReading: e.target.value }))}
                    />
                    {fieldErrors.lastReading && (
                      <span className="zones-field-error">{fieldErrors.lastReading}</span>
                    )}
                  </label>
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
                  <button type="submit" className="zones-submit-button" disabled={isSaving || isSelectedCustomerAtLimit}>
                    {isSaving ? "Saving…" : editingMeterId ? "Save Changes" : "Create Meter"}
                  </button>
                </div>

                {formError && (
                  <p className="zones-form-error zones-form-full" role="alert">
                    {formError}
                  </p>
                )}
              </form>
            )}
          </section>
        </div>
      )}

      <ConfirmDialog
        isOpen={Boolean(statusTarget && statusTarget.status !== 0)}
        title={`Activate meter "${statusTarget?.meterNumber}"?`}
        message="Activating this meter restores it to operational status."
        confirmText="Activate"
        loading={isUpdatingStatus}
        onCancel={() => {
          if (!isUpdatingStatus) setStatusTarget(null);
        }}
        onConfirm={() => void handleConfirmStatusToggle()}
      />

      <Modal
        isOpen={Boolean(statusTarget && statusTarget.status === 0)}
        title={statusTarget ? `Deactivate meter "${statusTarget.meterNumber}"?` : "Deactivate meter"}
        onClose={() => {
          if (!isUpdatingStatus) {
            setStatusTarget(null);
            setDeactivationReason("");
            setStatusModalError("");
          }
        }}
        footer={
          <div className="zones-action-group">
            <button
              type="button"
              className="zones-cancel-button"
              disabled={isUpdatingStatus}
              onClick={() => {
                setStatusTarget(null);
                setDeactivationReason("");
                setStatusModalError("");
              }}
            >
              Cancel
            </button>
            <button
              type="button"
              className="zones-submit-button"
              disabled={isUpdatingStatus}
              onClick={() => void handleConfirmStatusToggle()}
            >
              {isUpdatingStatus ? "Deactivating…" : "Deactivate"}
            </button>
          </div>
        }
      >
        <p style={{ marginTop: 0 }}>
          Deactivated meters stop active billing/reading workflows until reactivated. Provide an operational reason.
        </p>
        <label style={{ display: "grid", gap: "6px", fontWeight: 600 }}>
          Deactivation Reason *
          <textarea
            rows={3}
            required
            placeholder="e.g., Customer moved out, meter seal broken, scheduled replacement"
            value={deactivationReason}
            onChange={(event) => {
              setDeactivationReason(event.target.value);
              if (statusModalError) setStatusModalError("");
            }}
            style={{
              padding: "8px 10px",
              borderRadius: "8px",
              border: "1px solid var(--border-color)",
              background: "var(--input-background, var(--surface-background))",
              color: "var(--text-primary)",
              font: "inherit",
            }}
          />
        </label>
        {statusModalError && (
          <p className="zones-form-error" role="alert" style={{ marginTop: "8px" }}>
            {statusModalError}
          </p>
        )}
      </Modal>
    </main>
  );
}
