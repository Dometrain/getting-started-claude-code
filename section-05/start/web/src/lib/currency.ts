export const SUPPORTED_CURRENCIES = ["EUR", "USD", "GBP"] as const;
export const DEFAULT_CURRENCY = "EUR";

const formatters = new Map<string, Intl.NumberFormat>();

function formatterFor(currency: string): Intl.NumberFormat {
  let formatter = formatters.get(currency);
  if (!formatter) {
    formatter = new Intl.NumberFormat(undefined, { style: "currency", currency });
    formatters.set(currency, formatter);
  }
  return formatter;
}

export function formatCurrency(amount: number, currency: string): string {
  return formatterFor(currency).format(amount);
}
