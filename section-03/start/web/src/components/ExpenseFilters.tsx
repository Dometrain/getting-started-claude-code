import type { ChangeEvent } from "react";
import styles from "./ExpenseFilters.module.css";

interface ExpenseFiltersProps {
  from: string;
  to: string;
  onFromChange: (value: string) => void;
  onToChange: (value: string) => void;
  onClear: () => void;
  recentOnly: boolean;
  onToggleRecent: () => void;
  error?: string | null;
}

export function ExpenseFilters({
  from,
  to,
  onFromChange,
  onToChange,
  onClear,
  recentOnly,
  onToggleRecent,
  error,
}: ExpenseFiltersProps) {
  function handleFromChange(event: ChangeEvent<HTMLInputElement>) {
    onFromChange(event.target.value);
  }

  function handleToChange(event: ChangeEvent<HTMLInputElement>) {
    onToChange(event.target.value);
  }

  return (
    <div className={styles.filters}>
      <div className={styles.fields}>
        <label className={styles.field}>
          <span>From</span>
          <input type="date" value={from} onChange={handleFromChange} disabled={recentOnly} />
        </label>
        <label className={styles.field}>
          <span>To</span>
          <input type="date" value={to} onChange={handleToChange} disabled={recentOnly} />
        </label>
        <button type="button" onClick={onToggleRecent} aria-pressed={recentOnly} className={styles.toggle}>
          Last 7 days
        </button>
        <button type="button" onClick={onClear} disabled={!from && !to && !recentOnly}>
          Clear
        </button>
      </div>
      {error && (
        <p className={styles.error} role="alert">
          {error}
        </p>
      )}
    </div>
  );
}
