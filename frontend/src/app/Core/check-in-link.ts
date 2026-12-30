export interface CheckInLink {
  shiftId: number;
  token: string;
}

/** F44: reads the `/check-in?shift=&token=` link that ShiftQrService encodes in the staff QR. */
export function parseCheckInLink(value: string): CheckInLink | null {
  try {
    const params = new URL(value.trim()).searchParams;
    const shift = params.get('shift') ?? '';
    const token = (params.get('token') ?? '').trim();
    return /^[1-9]\d*$/.test(shift) && token ? { shiftId: Number(shift), token } : null;
  } catch {
    return null;
  }
}
