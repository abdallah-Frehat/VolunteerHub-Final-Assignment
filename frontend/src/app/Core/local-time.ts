/** The value of a `datetime-local` control: local time, without seconds. */
export function toLocalInput(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? ''
    : new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

/**
 * The API time for a `datetime-local` value. The control drops the seconds, so a value in the same
 * minute as a known time (the saved one, or the start or end of the event) keeps that exact time.
 */
export function fromLocalInput(value: string, ...known: (string | undefined)[]): string {
  const exact = known.find((time) => time !== undefined && toLocalInput(time) === value);
  return new Date(exact ?? value).toISOString();
}
