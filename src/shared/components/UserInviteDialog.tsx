import { useState } from "react";
import type { FormEvent } from "react";
import { SubmitButton } from "../../components/common";
import type { CreateManagedUserRequest, ManagedUserRole } from "../../services/userManagement";
import "./UserInviteDialog.css";

export interface InviteZoneOption {
  id: string;
  name: string;
}

interface UserInviteDialogProps {
  roles: ManagedUserRole[];
  zones: InviteZoneOption[];
  fixedZoneId?: string;
  onClose: () => void;
  onSubmit: (request: CreateManagedUserRequest) => Promise<void>;
}

export default function UserInviteDialog({
  roles,
  zones,
  fixedZoneId,
  onClose,
  onSubmit,
}: UserInviteDialogProps) {
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [role, setRole] = useState<ManagedUserRole>(roles[0] ?? "EndUser");
  const [zoneId, setZoneId] = useState(fixedZoneId ?? "");
  const [errors, setErrors] = useState({ name: "", email: "", zoneId: "" });
  const [error, setError] = useState("");
  const [isSaving, setIsSaving] = useState(false);

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const next = {
      name: name.trim() ? "" : "Name is required.",
      email: /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim()) ? "" : "Enter a valid email address.",
      zoneId: (fixedZoneId ?? zoneId) ? "" : "Select a zone.",
    };
    setErrors(next);
    if (next.name || next.email || next.zoneId || isSaving) return;
    setIsSaving(true);
    setError("");
    try {
      await onSubmit({ name: name.trim(), email: email.trim(), role, zoneId: fixedZoneId ?? zoneId });
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : "The invitation could not be created.");
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <div className="user-invite-overlay" role="presentation" onMouseDown={(event) => {
      if (event.target === event.currentTarget && !isSaving) onClose();
    }}>
      <form className="user-invite-dialog" role="dialog" aria-modal="true" aria-labelledby="invite-title" onSubmit={submit} noValidate>
        <h2 id="invite-title">Add user</h2>
        <p>We’ll email them a link to set their password.</p>
        <label>Name<input value={name} onChange={(event) => setName(event.target.value)} autoComplete="name" aria-invalid={Boolean(errors.name)} /></label>
        {errors.name && <span className="user-invite-error">{errors.name}</span>}
        <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} autoComplete="email" aria-invalid={Boolean(errors.email)} /></label>
        {errors.email && <span className="user-invite-error">{errors.email}</span>}
        {roles.length > 1 && <label>Role<select value={role} onChange={(event) => setRole(event.target.value as ManagedUserRole)}>
          {roles.map((value) => <option key={value} value={value}>{value === "ZoneAdmin" ? "Zone Admin" : "End User"}</option>)}
        </select></label>}
        {fixedZoneId ? <label>Zone<input value={zones.find((zone) => zone.id === fixedZoneId)?.name ?? "Assigned zone"} readOnly /></label>
          : <label>Zone<select value={zoneId} onChange={(event) => setZoneId(event.target.value)} aria-invalid={Boolean(errors.zoneId)}>
            <option value="">Select a zone</option>
            {zones.map((zone) => <option key={zone.id} value={zone.id}>{zone.name}</option>)}
          </select></label>}
        {errors.zoneId && <span className="user-invite-error">{errors.zoneId}</span>}
        {error && <p className="user-invite-error" role="alert">{error}</p>}
        <div className="user-invite-actions">
          <button type="button" className="user-invite-cancel" onClick={onClose} disabled={isSaving}>Cancel</button>
          <SubmitButton type="submit" isSaving={isSaving} savingText="Sending invite...">Create and invite</SubmitButton>
        </div>
      </form>
    </div>
  );
}
