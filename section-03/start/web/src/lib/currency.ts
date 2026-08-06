export const CURRENCY_LOCALE = "de-DE";
export const CURRENCY_CODE = "EUR";
export const ALLOWED_CURRENCIES = ["EUR", "USD", "GBP"] as const;

const formatters = new Map<string, Intl.NumberFormat>();

function getFormatter(currency: string): Intl.NumberFormat {
  let formatter = formatters.get(currency);
  if (!formatter) {
    formatter = new Intl.NumberFormat(CURRENCY_LOCALE, {
      style: "currency",
      currency,
    });
    formatters.set(currency, formatter);
  }
  return formatter;
}

export function formatCurrency(amount: number, currency: string = CURRENCY_CODE): string {
  return getFormatter(currency).format(amount);
}
