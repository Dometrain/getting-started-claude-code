import { useQuery } from "@tanstack/react-query";
import { listMonthlyTotals } from "../api/expenses";
import { formatCurrency } from "../lib/currency";
import styles from "./MonthlyTotals.module.css";

const monthFormatter = new Intl.DateTimeFormat(undefined, { month: "long", year: "numeric" });

function formatMonth(value: string): string {
  const [year, month] = value.split("-").map(Number);
  if (!year || !month) {
    return value;
  }
  return monthFormatter.format(new Date(year, month - 1, 1));
}

export function MonthlyTotals() {
  const query = useQuery({
    queryKey: ["expenses", "totals"],
    queryFn: ({ signal }) => listMonthlyTotals(signal),
  });

  let content;
  if (query.isPending) {
    content = <p className={styles.status}>Loading monthly totals...</p>;
  } else if (query.isError) {
    const message = query.error instanceof Error ? query.error.message : "Unknown error";
    content = (
      <p className={`${styles.status} ${styles.error}`} role="alert">
        Could not load monthly totals: {message}
      </p>
    );
  } else if (query.data.length === 0) {
    content = <p className={styles.status}>No expenses yet.</p>;
  } else {
    content = (
      <table className={styles.table}>
        <thead>
          <tr>
            <th scope="col">Month</th>
            <th scope="col" className={styles.amount}>
              Total
            </th>
          </tr>
        </thead>
        <tbody>
          {query.data.map((row) => (
            <tr key={`${row.month}-${row.currency}`}>
              <td>{formatMonth(row.month)}</td>
              <td className={styles.amount}>{formatCurrency(row.total, row.currency)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    );
  }

  return (
    <div className={styles.container}>
      <h2 className={styles.heading}>Monthly totals</h2>
      {content}
    </div>
  );
}
