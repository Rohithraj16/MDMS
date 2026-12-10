import { useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import { useApiRequest } from "../hooks/useApiRequest";
import {
  getEnterpriseSettings as getEnterpriseSettingsFull,
  updateEnterpriseSettings,
  runRetentionCleanup,
  type EnterpriseSettingsState,
} from "../services/enterpriseApi";
import "./SettingsPage.css";

const CURRENCY_OPTIONS = ["INR", "USD", "AED"];

const defaultSettings: EnterpriseSettingsState = {
  dataRetentionDays: 365,
  autoLogoutMinutes: 30,
  auditLogRetentionDays: 365,
  timeZone: "Asia/Kolkata",
  defaultLanguage: "en",
	dateFormat: "dd/MM/yyyy",
  currency: "INR",
  organizationName: "MDMS Demo Enterprise",
  supportEmail: "support@mdms.example.test",
  emailNotificationsEnabled: true,
  criticalAlertsEnabled: true,
  weeklyReportsEnabled: false,
};

export default function SettingsPage() {
  const { success: toastSuccess, error: toastError } = useToast();
  const request = useApiRequest("enterprise-settings", (signal) =>
    getEnterpriseSettingsFull(signal),
  );
  const [draft, setDraft] = useState<EnterpriseSettingsState | null>(null);
  const [saving, setSaving] = useState(false);
  const [savedMessage, setSavedMessage] = useState("");
  const [cleaning, setCleaning] = useState(false);

  const settings = draft ?? request.data ?? defaultSettings;

  function updateSetting<K extends keyof EnterpriseSettingsState>(
    key: K,
    value: EnterpriseSettingsState[K],
  ) {
    setDraft((previous) => ({ ...(previous ?? settings), [key]: value }));
    setSavedMessage("");
  }

  async function handleSave() {
    if (settings.dataRetentionDays < 30 || settings.auditLogRetentionDays < 30) {
      const msg = "Retention periods must be at least 30 days.";
      setSavedMessage(msg);
      toastError(msg);
      return;
    }

    if (!settings.autoLogoutMinutes || settings.autoLogoutMinutes < 5) {
      const msg = "Auto-logout must be at least 5 minutes.";
      setSavedMessage(msg);
      toastError(msg);
      return;
    }

    if (!settings.currency.trim()) {
      const msg = "Select a default currency.";
      setSavedMessage(msg);
      toastError(msg);
      return;
    }

    setSaving(true);
    setSavedMessage("");
    try {
      const updated = await updateEnterpriseSettings(settings);
      setDraft(updated);
      setSavedMessage("Enterprise settings saved.");
      toastSuccess("Enterprise settings saved.");
      request.retry();
    } catch (err: unknown) {
      const msg = getErrorMessage(err);
      setSavedMessage(msg);
      toastError(msg);
    } finally {
      setSaving(false);
    }
  }

  async function handleRetentionCleanup() {
    setCleaning(true);
    try {
      const result = await runRetentionCleanup();
      const message = `Retention complete: ${result.meterReadingsRemoved} readings, ${result.notificationsRemoved} notifications, ${result.notificationDeliveriesRemoved} messages and ${result.auditEntriesRemoved} audit entries removed.`;
      setSavedMessage(message);
      toastSuccess(message);
    } catch (error: unknown) {
      toastError(getErrorMessage(error));
    } finally {
      setCleaning(false);
    }
  }

  function handleReset() {
    setDraft(request.data ?? defaultSettings);
    setSavedMessage("");
    toastSuccess("Settings reset to saved server values.");
  }

  const currencyOptions = [
    ...new Set([
      ...(settings.currency ? [settings.currency] : []),
      ...CURRENCY_OPTIONS,
    ]),
  ];

  return (
    <div className="enterprise-settings-page">
      <PageHeader
        title="Enterprise Settings"
        subtitle="Configure platform policies, security, localization and notification preferences."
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
      ) : (
        <div className="settings-layout">
          <div className="settings-main">
            <section className="settings-card">
              <div className="settings-section-heading">
                <span className="settings-section-icon retention-icon">◷</span>
                <div>
                  <h2>Data Retention</h2>
                  <p>Define how long platform data should be retained.</p>
                </div>
              </div>

              <div className="settings-fields-grid">
                <div className="settings-field">
                  <label htmlFor="data-retention">Data retention period</label>
                  <select
                    id="data-retention"
                    value={String(settings.dataRetentionDays)}
                    onChange={(event) =>
                      updateSetting("dataRetentionDays", Number(event.target.value))
                    }
                  >
                    <option value="30">30 days</option>
                    <option value="90">90 days</option>
                    <option value="180">180 days</option>
                    <option value="365">1 year</option>
                    <option value="730">2 years</option>
                  </select>
                </div>
              </div>
              <button type="button" className="settings-reset-button" disabled={cleaning || saving} onClick={() => void handleRetentionCleanup()}>
                {cleaning ? "Cleaning up…" : "Run retention cleanup now"}
              </button>
            </section>

            <section className="settings-card">
              <div className="settings-section-heading">
                <span className="settings-section-icon security-icon">⌑</span>
                <div>
                  <h2>Security Policies</h2>
                  <p>Configure session security preferences.</p>
                </div>
              </div>

              <div className="settings-fields-grid">
                <div className="settings-field">
                  <label htmlFor="auto-logout">Automatic logout</label>
                  <select
                    id="auto-logout"
                    value={String(settings.autoLogoutMinutes)}
                    onChange={(event) =>
                      updateSetting("autoLogoutMinutes", Number(event.target.value))
                    }
                  >
                    <option value="15">15 minutes</option>
                    <option value="30">30 minutes</option>
                    <option value="60">1 hour</option>
                    <option value="120">2 hours</option>
                  </select>
                </div>
              </div>
            </section>

            <section className="settings-card">
              <div className="settings-section-heading">
                <span className="settings-section-icon audit-icon">▤</span>
                <div>
                  <h2>Audit Log Configuration</h2>
                  <p>Set the retention period for audit activity records.</p>
                </div>
              </div>

              <div className="settings-fields-grid">
                <div className="settings-field">
                  <label htmlFor="audit-retention">Audit log retention period</label>
                  <select
                    id="audit-retention"
                    value={String(settings.auditLogRetentionDays)}
                    onChange={(event) =>
                      updateSetting("auditLogRetentionDays", Number(event.target.value))
                    }
                  >
                    <option value="30">30 days</option>
                    <option value="90">90 days</option>
                    <option value="180">180 days</option>
                    <option value="365">1 year</option>
                    <option value="730">2 years</option>
                  </select>
                </div>
              </div>
            </section>

            <section className="settings-card">
              <div className="settings-section-heading">
                <span className="settings-section-icon localization-icon">◎</span>
                <div>
                  <h2>Localization</h2>
                  <p>Set the default regional preferences for the platform.</p>
                </div>
              </div>

              <div className="settings-fields-grid">
                <div className="settings-field">
                  <label htmlFor="timezone">Timezone</label>
                  <select
                    id="timezone"
                    value={settings.timeZone}
                    onChange={(event) => updateSetting("timeZone", event.target.value)}
                  >
                    <option value="Asia/Kolkata">India Standard Time (IST)</option>
                    <option value="UTC">UTC</option>
                    <option value="Asia/Dubai">Gulf Standard Time</option>
                    <option value="Europe/London">UK Time</option>
                  </select>
                </div>

                <div className="settings-field">
                  <label htmlFor="language">Default language</label>
                  <select
                    id="language"
                    value={settings.defaultLanguage}
                    onChange={(event) => updateSetting("defaultLanguage", event.target.value)}
                  >
                    <option value="en">English</option>
                    <option value="hi">Hindi</option>
                    <option value="te">Telugu</option>
                  </select>
                </div>

                <div className="settings-field">
                  <label htmlFor="currency">Default currency</label>
                  <select
                    id="currency"
                    value={settings.currency}
                    onChange={(event) => updateSetting("currency", event.target.value)}
                  >
                    {currencyOptions.map((option) => (
                      <option key={option} value={option}>
                        {option}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="settings-field">
                  <label htmlFor="date-format">Date format</label>
                  <select id="date-format" value={settings.dateFormat} onChange={(event) => updateSetting("dateFormat", event.target.value)}>
                    <option value="dd/MM/yyyy">DD/MM/YYYY</option>
                    <option value="MM/dd/yyyy">MM/DD/YYYY</option>
                    <option value="yyyy-MM-dd">YYYY-MM-DD</option>
                  </select>
                </div>
              </div>
            </section>

            <section className="settings-card">
              <div className="settings-section-heading">
                <span className="settings-section-icon notification-icon">♧</span>
                <div>
                  <h2>Notification Preferences</h2>
                  <p>Choose which platform notifications are enabled by default.</p>
                </div>
              </div>

              <div className="settings-options">
                <label className="settings-option">
                  <span>
                    <strong>Email notifications</strong>
                    <small>Receive platform updates through email.</small>
                  </span>
                  <input
                    type="checkbox"
                    checked={settings.emailNotificationsEnabled}
                    onChange={(event) =>
                      updateSetting("emailNotificationsEnabled", event.target.checked)
                    }
                  />
                </label>

                <label className="settings-option">
                  <span>
                    <strong>Critical alert notifications</strong>
                    <small>Notify administrators about critical meter alerts.</small>
                  </span>
                  <input
                    type="checkbox"
                    checked={settings.criticalAlertsEnabled}
                    onChange={(event) =>
                      updateSetting("criticalAlertsEnabled", event.target.checked)
                    }
                  />
                </label>

                <label className="settings-option">
                  <span>
                    <strong>Weekly reports</strong>
                    <small>Enable scheduled weekly consumption summaries.</small>
                  </span>
                  <input
                    type="checkbox"
                    checked={settings.weeklyReportsEnabled}
                    onChange={(event) =>
                      updateSetting("weeklyReportsEnabled", event.target.checked)
                    }
                  />
                </label>
              </div>
            </section>

            {savedMessage && (
              <div className="settings-feedback settings-feedback-success" role="status">
                {savedMessage}
              </div>
            )}

            <div className="settings-actions">
              <button
                type="button"
                className="settings-reset-button"
                disabled={saving}
                onClick={handleReset}
              >
                Reset to Server Values
              </button>

              <button
                type="button"
                className="settings-save-button"
                disabled={saving}
                onClick={() => void handleSave()}
              >
                {saving ? "Saving…" : "Save Configuration"}
              </button>
            </div>
          </div>

          <aside className="settings-sidebar">
            <div className="settings-summary-card">
              <h3>Current Configuration</h3>
              <div>
                <span>Timezone</span>
                <strong>{settings.timeZone}</strong>
              </div>
              <div>
                <span>Currency</span>
                <strong>{settings.currency}</strong>
              </div>
              <div>
                <span>Language</span>
                <strong>
                  {settings.defaultLanguage === "en"
                    ? "English"
                    : settings.defaultLanguage === "hi"
                      ? "Hindi"
                      : "Telugu"}
                </strong>
              </div>
              <div>
                <span>Audit retention</span>
                <strong>{settings.auditLogRetentionDays} days</strong>
              </div>
            </div>
          </aside>
        </div>
      )}
    </div>
  );
}
