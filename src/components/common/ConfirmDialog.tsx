import { useEffect, useId, type ReactNode } from "react";
import "./ConfirmDialog.css";

interface ConfirmDialogProps {
  isOpen: boolean;
  title: string;
  message: string;
  onConfirm: () => void | Promise<void>;
  onCancel: () => void;
  extraContent?: ReactNode;
  confirmText?: string;
  cancelText?: string;
  loadingText?: string;
  loading?: boolean;
}

export function ConfirmDialog({
  isOpen,
  title,
  message,
  onConfirm,
  onCancel,
  extraContent,
  confirmText = "Confirm",
  cancelText = "Cancel",
  loadingText = "Loading...",
  loading = false,
}: ConfirmDialogProps) {
  const titleId = useId();

  useEffect(() => {
    if (!isOpen) {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape" && !loading) {
        onCancel();
      }
    };

    document.addEventListener("keydown", handleKeyDown);
    return () => document.removeEventListener("keydown", handleKeyDown);
  }, [isOpen, loading, onCancel]);

  if (!isOpen) {
    return null;
  }

  return (
    <div
      className="confirm-dialog__overlay"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !loading) {
          onCancel();
        }
      }}
    >
      <section
        className="confirm-dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={loading}
      >
        <header className="confirm-dialog__header">
          <h2 id={titleId}>{title}</h2>
        </header>
        <div className="confirm-dialog__body">
          <p>{message}</p>
          {extraContent}
        </div>
        <footer className="confirm-dialog__actions">
          <button type="button" onClick={onCancel} disabled={loading}>
            {cancelText}
          </button>
          <button type="button" onClick={onConfirm} disabled={loading}>
            {loading ? loadingText : confirmText}
          </button>
        </footer>
      </section>
    </div>
  );
}
