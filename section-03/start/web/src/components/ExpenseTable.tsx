import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { listExpenses, listRecentExpenses, type Expense } from "../api/expenses";
import { formatCurrency } from "../lib/currency";
import { ExpenseFilters } from "./ExpenseFilters";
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
  const [recentOnly, setRecentOnly] = useState(false);

  const rangeError = !recentOnly && from && to && from > to ? "From date must not be after to date." : null;

  const query = useQuery({
    queryKey: recentOnly ? ["expenses", "recent"] : ["expenses", { from, to }],
    queryFn: ({ signal }) => (recentOnly ? listRecentExpenses(signal) : listExpenses({ from, to }, signal)),
    enabled: !rangeError,
  });

  function handleClear() {
    setFrom("");
    setTo("");
    setRecentOnly(false);
  }

  function handleToggleRecent() {
    setRecentOnly((current) => !current);
  }

  const filters = (
    <ExpenseFilters
      from={from}
      to={to}
      onFromChange={setFrom}
      onToChange={setTo}
      onClear={handleClear}
      recentOnly={recentOnly}
      onToggleRecent={handleToggleRecent}
      error={rangeError}
    />
  );

  if (rangeError) {
    return filters;
  }

  if (query.isPending) {
    return (
      <>
        {filters}
        <p className={styles.status}>Loading expenses...</p>
      </>
    );
  }

  if (query.isError) {
    const message = query.error instanceof Error ? query.error.message : "Unknown error";
    return (
      <>
        {filters}
        <p className={`${styles.status} ${styles.error}`} role="alert">Could not load expenses: {message}</p>
      </>
    );
  }

  const expenses = [...query.data].sort(byDateDescending);

  if (expenses.length === 0) {
    return (
      <>
        {filters}
        <p className={styles.status}>No expenses yet. Add your first one above.</p>
      </>
    );
  }

  return (
    <>
      {filters}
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
    </>
  );
}
