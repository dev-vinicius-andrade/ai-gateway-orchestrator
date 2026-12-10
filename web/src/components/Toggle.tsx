export interface ToggleProps {
  checked: boolean;
  onChange(v: boolean): void;
  label: string;
  disabled?: boolean;
  /** Exposes the control as role="switch" instead of a checkbox. */
  asSwitch?: boolean;
  /** Accessible name when the visible label alone is ambiguous (e.g. one per list row). */
  accessibleName?: string;
  /** Id of an element that explains the control (e.g. why it is disabled). */
  describedBy?: string;
}

export function Toggle({ checked, onChange, label, disabled, asSwitch, accessibleName, describedBy }: ToggleProps) {
  return (
    <label className="toggle">
      <input
        type="checkbox"
        className="toggle__input"
        role={asSwitch ? "switch" : undefined}
        aria-label={accessibleName}
        aria-describedby={describedBy}
        checked={checked}
        disabled={disabled}
        onChange={(event) => onChange(event.target.checked)}
      />
      <span className="toggle__track" aria-hidden="true" />
      <span className="toggle__label">{label}</span>
    </label>
  );
}
