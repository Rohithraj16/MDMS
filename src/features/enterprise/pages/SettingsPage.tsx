import { useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import PageHeader from "../../../shared/components/PageHeader";
import { useApiRequest } from "../hooks/useApiRequest";
import { getEnterpriseSettings } from "../services/settingsApi";
import "./SettingsPage.css";

const CURRENCY_OPTIONS = ["INR", "USD", "AED"];

export default function SettingsPage() {
  const request = useApiRequest("enterprise-settings", (signal) =>
    getEnterpriseSettings(signal),
  );
  const [currencyOverride, setCurrencyOverride] = useState<string | null>(null);
  const { success: toastSuccess, error: toastError } = useToast();
  const currency = currencyOverride ?? request.data?.currency ?? "";

  function handleSave() {
    if (!currency.trim()) {
      toastError("Enter a currency before validating settings.");
      return;
    }

    toastSuccess("Currency validated. No changes were saved.");
  }

  function handleReset() {
    setCurrencyOverride(null);
    toastSuccess("Currency reset to the value returned by the server.");
  }

  const currencyOptions = [
    ...new Set([
      ...(request.data?.currency ? [request.data.currency] : []),
      ...CURRENCY_OPTIONS,
    ]),
  ];

  return (
    <div className="enterprise-settings-page">
      <PageHeader
        title="Enterprise Settings"
        subtitle="View enterprise settings and validate supported changes."
      />

      {request.isLoading ? (
        <p role="status">Loading enterprise settings…</p>
      ) : request.error ? (
        <div role="alert">
          <p>{request.error}</p>
          <button type="button" onClick={request.retry}>
            Try again
          </button>
        </div>
      ) : request.data ? (
        <>
          <div className="settings-intro">
            <div className="settings-intro-icon">⚙</div>
            <div>
              <h2>Platform Configuration</h2>
              <p>
                Only the currency setting is currently supported by the
                enterprise settings API.
              </p>
            </div>
            <span className="settings-mode-label">Read-only API</span>
          </div>

          <div className="settings-layout">
            <div className="settings-main">
              <section className="settings-card">
                <div className="settings-section-heading">
                  <span className="settings-section-icon localization-icon">
                    ◎
                  </span>
                  <div>
                    <h2>Localization</h2>
                    <p>Review and validate the enterprise currency.</p>
                  </div>
                </div>

                <div className="settings-fields-grid">
                  <div className="settings-field">
                    <label htmlFor="currency">Default currency</label>
                    <select
                      id="currency"
                      value={currency}
                      onChange={(event) =>
                        setCurrencyOverride(event.target.value)
                      }
                    >
                      <option value="">Select a currency</option>
                      {currencyOptions.map((option) => (
                        <option key={option} value={option}>
                          {option}
                        </option>
                      ))}
                    </select>
                    <small>
                      Changes are validated locally and are not saved to the
                      server.
                    </small>
                  </div>
                </div>
              </section>

              {request.data.unsupportedFields.length > 0 && (
                <section className="settings-card" aria-label="Unsupported settings">
                  <div className="settings-section-heading">
                    <span className="settings-section-icon security-icon">
                      ⓘ
                    </span>
                    <div>
                      <h2>Unavailable Settings</h2>
                      <p>
                        The API does not currently support these enterprise
                        settings.
                      </p>
                    </div>
                  </div>
                  <ul>
                    {request.data.unsupportedFields.map((field) => (
                      <li key={field}>{field}</li>
                    ))}
                  </ul>
                </section>
              )}

              <div className="settings-actions">
                <button
                  type="button"
                  className="settings-reset-button"
                  onClick={handleReset}
                >
                  Reset to Server Value
                </button>
                <button
                  type="button"
                  className="settings-save-button"
                  onClick={handleSave}
                >
                  Validate Configuration
                </button>
              </div>
            </div>

            <aside className="settings-sidebar">
              <div className="settings-info-card">
                <span className="settings-info-icon">ⓘ</span>
                <h3>Configuration Information</h3>
                <p>
                  Enterprise settings are loaded from the server. Editing is
                  validation-only in this phase; no changes are persisted.
                </p>
              </div>
              <div className="settings-summary-card">
                <h3>Current Configuration</h3>
                <div>
                  <span>Currency</span>
                  <strong>{request.data.currency ?? "Not configured"}</strong>
                </div>
                <div>
                  <span>Unsupported fields</span>
                  <strong>{request.data.unsupportedFields.length}</strong>
                </div>
              </div>
            </aside>
          </div>
        </>
      ) : (
        <p role="status">No enterprise settings are available.</p>
      )}
    </div>
  );
}
