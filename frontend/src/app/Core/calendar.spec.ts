import { dayKey, fromDayKey, startOfWeek } from './calendar';

describe('calendar', () => {
  it('starts weeks on Sunday and reads only real days', () => {
    expect(dayKey(startOfWeek(new Date(2026, 11, 30, 18)))).toBe('2026-12-27');
    expect(dayKey(fromDayKey('2026-12-30') as Date)).toBe('2026-12-30');
    expect(fromDayKey('2026-02-31')).toBeNull();
    expect(fromDayKey('nonsense')).toBeNull();
  });
});
