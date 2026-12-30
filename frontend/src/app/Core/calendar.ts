/** Local calendar days. All API times are UTC; the reader sees their own time zone. */
export function startOfDay(value: string | number | Date): Date {
  const date = new Date(value);
  date.setHours(0, 0, 0, 0);
  return date;
}

/** Adds days by calendar date, so a clock change does not move the result. */
export function addDays(value: Date, days: number): Date {
  const date = new Date(value);
  date.setDate(date.getDate() + days);
  return date;
}

/** The week starts on Sunday, the first working day in Jordan. */
export function startOfWeek(value: string | number | Date): Date {
  const date = startOfDay(value);
  return addDays(date, -date.getDay());
}

/** yyyy-MM-dd of the local day. */
export function dayKey(value: string | number | Date): string {
  const date = new Date(value);
  const two = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}`;
}

/** Local midnight of a yyyy-MM-dd text, or null. */
export function fromDayKey(value: string): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  if (!match) return null;
  const date = new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
  return dayKey(date) === value ? date : null;
}
