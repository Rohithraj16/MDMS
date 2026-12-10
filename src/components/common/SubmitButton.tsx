import type { ButtonHTMLAttributes, ReactNode } from "react";
import "./SubmitButton.css";

interface SubmitButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  isSaving: boolean;
  children?: ReactNode;
  savingText?: string;
}

export function SubmitButton({
  isSaving,
  children = "Submit",
  savingText = "Saving...",
  disabled,
  className,
  type = "submit",
  ...buttonProps
}: SubmitButtonProps) {
  const classes = ["common-submit-button", className].filter(Boolean).join(" ");

  return (
    <button
      {...buttonProps}
      type={type}
      className={classes}
      disabled={disabled || isSaving}
      aria-busy={isSaving}
    >
      {isSaving ? (
        <span className="common-submit-button__content">
          <span className="common-submit-button__spinner" aria-hidden="true" />
          <span>{savingText}</span>
        </span>
      ) : (
        children
      )}
    </button>
  );
}
