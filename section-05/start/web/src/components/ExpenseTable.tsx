import { useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { listExpenses, type Expense } from "../api/expenses";
import { formatCurrency } from "../lib/currency";
import styles from "./ExpenseTable.module.css";

const dateFormatter = new Intl.DateTimeFormat(undefined, { dateStyle: "medium" });

function formatDate(value: string): string {
  const [year, month, day] = value.split("-").map(Number);
  if (!year || !month || !day) {
    return value;
  }
  return dateFormatter.format(new Date(year, month - 1, day));
}

function byDateDescending(a: Expense, b: Expense): number {
  if (a.date === b.date) {
    return b.createdAt.localeCompare(a.createdAt);
  }
  return b.date.localeCompare(a.date);
}

export function ExpenseTable() {
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const hasFilter = from !== "" || to !== "";

  const query = useQuery({
    queryKey: ["expenses", { from, to }],
    queryFn: ({ signal }) => listExpenses({ from: from || undefined, to: to || undefined }, signal),
  });

  function clearFilters() {
    setFrom("");
    setTo("");
  }

  let content: ReactNode;
  if (query.isPending) {
    content = <p className={styles.status}>Loading expenses...</p>;
  } else if (query.isError) {
    const message = query.error instanceof Error ? query.error.message : "Unknown error";
    content = <p className={`${styles.status} ${styles.error}`} role="alert">Could not load expenses: {message}</p>;
  } else {
    const expenses = [...query.data].sort(byDateDescending);
    if (expenses.length === 0) {
      content = (
        <p className={styles.status}>
          {hasFilter ? "No expenses in this date range." : "No expenses yet. Add your first one above."}
        </p>
      );
    } else {
      content = (
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">Date</th>
              <th scope="col">Description</th>
              <th scope="col" className={styles.amount}>Amount</th>
            </tr>
          </thead>
          <tbody>
            {expenses.map((expense) => (
              <tr key={expense.id}>
                <td>{formatDate(expense.date)}</td>
                <td>{expense.description}</td>
                <td className={styles.amount}>{formatCurrency(expense.amount, expense.currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      );
    }
  }

  return (
    <div className={styles.container}>
      <div className={styles.filters}>
        <label className={styles.filterField}>
          <span>From</span>
          <input
            type="date"
            value={from}
            max={to || undefined}
            onChange={(event) => setFrom(event.target.value)}
          />
        </label>
        <label className={styles.filterField}>
          <span>To</span>
          <input
            type="date"
            value={to}
            min={from || undefined}
            onChange={(event) => setTo(event.target.value)}
          />
        </label>
        {hasFilter && (
          <button type="button" className={styles.clearButton} onClick={clearFilters}>
            Clear filters
          </button>
        )}
      </div>
      {content}
    </div>
  );
}
