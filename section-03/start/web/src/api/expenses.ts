export interface Expense {
  id: string;
  amount: number;
  currency: string;
  description: string;
  date: string;
  createdAt: string;
}

export interface CreateExpenseInput {
  amount: number;
  currency: string;
  description: string;
  date: string;
}

export interface ExpenseDateRangeFilter {
  from?: string;
  to?: string;
}

const ENDPOINT = "/api/expenses";

async function readError(response: Response): Promise<string> {
  const text = await response.text();
  return text || `${response.status} ${response.statusText}`;
}

export async function listExpenses(
  filter?: ExpenseDateRangeFilter,
  signal?: AbortSignal,
): Promise<Expense[]> {
  const params = new URLSearchParams();
  if (filter?.from) {
    params.set("from", filter.from);
  }
  if (filter?.to) {
    params.set("to", filter.to);
  }
  const query = params.toString();

  const response = await fetch(query ? `${ENDPOINT}?${query}` : ENDPOINT, { signal });
  if (!response.ok) {
    throw new Error(await readError(response));
  }
  return (await response.json()) as Expense[];
}

export async function listRecentExpenses(signal?: AbortSignal): Promise<Expense[]> {
  const response = await fetch(`${ENDPOINT}/recent`, { signal });
  if (!response.ok) {
    throw new Error(await readError(response));
  }
  return (await response.json()) as Expense[];
}

export async function createExpense(input: CreateExpenseInput): Promise<Expense> {
  const response = await fetch(ENDPOINT, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(input),
  });
  if (!response.ok) {
    throw new Error(await readError(response));
  }
  return (await response.json()) as Expense;
}
