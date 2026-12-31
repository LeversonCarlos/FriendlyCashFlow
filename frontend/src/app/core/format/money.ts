export function parseAmount(text: string | null | undefined): number | null {
  const cleaned = (text ?? '').replace(/[^\d.,-]/g, '');
  if (!/\d/.test(cleaned)) return null;

  const negative = cleaned.startsWith('-');
  const digits = cleaned.replace(/-/g, '');
  const lastSeparator = Math.max(digits.lastIndexOf(','), digits.lastIndexOf('.'));
  const decimals = lastSeparator < 0 ? 0 : digits.length - lastSeparator - 1;
  const separators = digits.replace(/\d/g, '').length;

  const isDecimal = lastSeparator >= 0 && decimals <= 2 && !(separators > 1 && decimals === 0);
  const whole = (isDecimal ? digits.slice(0, lastSeparator) : digits).replace(/[.,]/g, '');
  const fraction = isDecimal ? digits.slice(lastSeparator + 1) : '';

  const amount = Number(`${whole || '0'}.${fraction || '0'}`);
  if (!Number.isFinite(amount)) return null;
  return Math.round((negative ? -amount : amount) * 100) / 100;
}

export const roundCents = (value: number) => Math.round(value * 100) / 100;
