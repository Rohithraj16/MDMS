import { useEffect, useState, type FormEvent } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { validateConfirm, validateEmail, validatePassword } from "../../auth/utils/validators";
import PasswordInputField from "../../../shared/components/PasswordInputField";
import { extractApiValidation } from "../services/enterpriseApi";
import { createAdminUser } from "../services/usersApi";
import { getZones } from "../services/zonesApi";
import type { ZoneDto } from "../types/Enterprise";

interface AddAdminDialogProps {
  isOpen: boolean;
  onClose: () => void;
  onCreated?: () => void;
}

export default function AddAdminDialog({
  isOpen,
  onClose,
  onCreated,
}: AddAdminDialogProps) {
  const { success: toastSuccess, error: toastError } = useToast();
  const [role, setRole] = useState<"Enterprise" | "ZoneAdmin">("ZoneAdmin");
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [zoneId, setZoneId] = useState("");
  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [zonesState, setZonesState] = useState<{ open: boolean; items: ZoneDto[] }>({
    open: false,
    items: [],
  });
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const zones = zonesState.items;
  const isLoadingZones = isOpen && !zonesState.open;

  useEffect(() => {
    if (!isOpen) return;
    const controller = new AbortController();
    getZones({ page: 1, pageSize: 100, status: "Active", sortBy: "name", sortDir: "asc" }, controller.signal)
      .then((res) => {
        if (controller.signal.aborted) return;
        const available = res.items.filter((z) => !z.adminName || z.adminName === "Unassigned");
        setZonesState({ open: true, items: available });
        setZoneId((prev) =>
          available.some((z) => z.id === prev) ? prev : (available[0]?.id ?? ""),
        );
      })
      .catch(() => {
        if (!controller.signal.aborted) setZonesState({ open: true, items: [] });
      });
    return () => controller.abort();
  }, [isOpen]);

  useEffect(() => {
    if (!isOpen) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape" && !isSubmitting) onClose();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [isOpen, isSubmitting, onClose]);

  if (!isOpen) return null;

  function resetForm() {
    setName("");
    setEmail("");
    setPhone("");
    setPassword("");
    setConfirmPassword("");
    setFieldErrors({});
    setFormError(null);
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isSubmitting) return;

    const nextErrors: Record<string, string> = {};
    if (name.trim().length < 2) nextErrors.name = "Full name must be at least 2 characters.";
    const emailErr = validateEmail(email);
    if (emailErr) nextErrors.email = emailErr;
    if (phone.trim().length < 6) nextErrors.phone = "Phone number must be at least 6 characters.";
    if (role === "ZoneAdmin" && !zoneId) {
      nextErrors.zoneId = "Select an active unassigned zone for the Zone Admin.";
    }
    const passwordErr = validatePassword(password);
    if (passwordErr) nextErrors.password = passwordErr;
    const confirmErr = validateConfirm(password, confirmPassword);
    if (confirmErr) nextErrors.confirmPassword = confirmErr;

    if (Object.keys(nextErrors).length > 0) {
      setFieldErrors(nextErrors);
      setFormError("Please fix the highlighted fields.");
      return;
    }

    setIsSubmitting(true);
    setFieldErrors({});
    setFormError(null);
    try {
      const created = await createAdminUser({
        name: name.trim(),
        email: email.trim(),
        phone: phone.trim(),
        role,
        zoneId: role === "ZoneAdmin" ? zoneId : null,
        password,
      });
      toastSuccess(
        `${role === "Enterprise" ? "Enterprise Admin" : "Zone Admin"} "${created.name}" created.`,
      );
      resetForm();
      onCreated?.();
      onClose();
    } catch (err: unknown) {
      const parsed = extractApiValidation(err);
      setFieldErrors(parsed.fieldErrors);
      setFormError(parsed.message);
      toastError(parsed.message);
    } finally {
      setIsSubmitting(false);
    }
  }

  return (
    <div
      className="zones-modal-overlay"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !isSubmitting) onClose();
      }}
    >
      <section
        className="zones-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="add-admin-dialog-title"
      >
        <div className="zones-form-heading">
          <div>
            <h2 id="add-admin-dialog-title">Create Administrator Account</h2>
            <p>Assign role permissions, optional zone ownership, and initial sign-in credentials.</p>
          </div>
          <button
            type="button"
            className="zones-close-button"
            onClick={onClose}
            disabled={isSubmitting}
            aria-label="Close"
          >
            ×
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="zones-form" noValidate>
          <label>
            Administrator Role *
            <select
              value={role}
              disabled={isSubmitting}
              onChange={(e) => {
                setRole(e.target.value as "Enterprise" | "ZoneAdmin");
                setFieldErrors((prev) => ({ ...prev, zoneId: "" }));
              }}
            >
              <option value="ZoneAdmin">Zone Admin</option>
              <option value="Enterprise">Enterprise Admin</option>
            </select>
          </label>

          {role === "ZoneAdmin" ? (
            <label>
              Assigned Zone *
              <select
                value={zoneId}
                disabled={isSubmitting || isLoadingZones || zones.length === 0}
                onChange={(e) => setZoneId(e.target.value)}
              >
                <option value="">
                  {isLoadingZones
                    ? "Loading unassigned zones…"
                    : zones.length === 0
                      ? "No unassigned active zones available"
                      : "Select a zone"}
                </option>
                {zones.map((z) => (
                  <option key={z.id} value={z.id}>
                    {z.name} ({z.pincode})
                  </option>
                ))}
              </select>
              {fieldErrors.zoneId && <span className="zones-field-error">{fieldErrors.zoneId}</span>}
            </label>
          ) : (
            <div className="zones-field-hint" style={{ alignSelf: "end", paddingBottom: "8px" }}>
              Enterprise Admins receive organization-wide permissions across all zones.
            </div>
          )}

          <label>
            Full Name *
            <input
              value={name}
              disabled={isSubmitting}
              onChange={(e) => setName(e.target.value)}
              placeholder="Aarav Mehta"
            />
            {fieldErrors.name && <span className="zones-field-error">{fieldErrors.name}</span>}
          </label>

          <label>
            Email Address *
            <input
              type="email"
              value={email}
              disabled={isSubmitting}
              onChange={(e) => setEmail(e.target.value)}
              placeholder="admin@mdms.local"
            />
            {fieldErrors.email && <span className="zones-field-error">{fieldErrors.email}</span>}
          </label>

          <label className="zones-form-full">
            Phone Number *
            <input
              value={phone}
              disabled={isSubmitting}
              onChange={(e) => setPhone(e.target.value)}
              placeholder="+91 98765 43210"
            />
            {fieldErrors.phone && <span className="zones-field-error">{fieldErrors.phone}</span>}
          </label>

          <div className="zones-form-full">
            <PasswordInputField
              label="Password"
              required
              showStrength
              value={password}
              disabled={isSubmitting}
              error={fieldErrors.password}
              onChange={setPassword}
            />
          </div>

          <div className="zones-form-full">
            <PasswordInputField
              label="Confirm Password"
              required
              placeholder="Re-enter password"
              value={confirmPassword}
              disabled={isSubmitting}
              error={fieldErrors.confirmPassword}
              onChange={setConfirmPassword}
            />
          </div>

          {formError && (
            <p className="zones-form-error zones-form-full" role="alert">
              {formError}
            </p>
          )}

          <div className="zones-form-actions">
            <button
              type="button"
              className="zones-cancel-button"
              onClick={onClose}
              disabled={isSubmitting}
            >
              Cancel
            </button>
            <button type="submit" className="zones-submit-button" disabled={isSubmitting}>
              {isSubmitting ? "Creating…" : "Create Administrator"}
            </button>
          </div>
        </form>
      </section>
    </div>
  );
}
