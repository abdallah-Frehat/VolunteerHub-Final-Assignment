import { convertToParamMap } from '@angular/router';
import {
  DEFAULT_EVENT_QUERY,
  optionalIntParam,
  positiveIntParam,
  readEventQueryState,
  readRouteId,
  toBackendEventQuery,
  toQueryParams,
} from './query-params';

const params = (values: Record<string, string>) => convertToParamMap(values);

describe('F25 typed URL query and route param helpers', () => {
  it('returns defaults for empty query params', () => {
    expect(readEventQueryState(params({}))).toEqual(DEFAULT_EVENT_QUERY);
  });

  it('converts all verified event filter names to typed values', () => {
    const state = readEventQueryState(
      params({
        search: '  garden  ',
        city: 'Amman',
        skillId: '3',
        fromDate: '2027-01-01',
        toDate: '2027-12-31',
        sortBy: 'startDate',
        sortDir: 'DESC',
        page: '4',
        pageSize: '25',
      }),
    );
    expect(state).toEqual({
      search: 'garden',
      city: 'Amman',
      skillId: 3,
      fromDate: '2027-01-01',
      toDate: '2027-12-31',
      sortBy: 'startDate',
      sortDir: 'desc',
      page: 4,
      pageSize: 25,
    });
    expect(toBackendEventQuery(state)).toEqual({
      page: 4,
      pageSize: 25,
      search: 'garden',
      city: 'Amman',
      skillId: 3,
      fromDate: '2027-01-01',
      toDate: '2027-12-31',
      sortBy: 'startDate',
      sortDir: 'desc',
    });
  });

  it('rejects malformed ids, pages and sort directions', () => {
    expect(readRouteId(params({ id: '42' }))).toBe(42);
    expect(readRouteId(params({ id: 'abc' }))).toBeNull();
    expect(readRouteId(params({ id: '-3' }))).toBeNull();
    expect(readRouteId(params({}))).toBeNull();
    expect(optionalIntParam(params({ skillId: '0' }), 'skillId')).toBeNull();
    expect(positiveIntParam(params({ page: 'x' }), 'page', 1)).toBe(1);
    expect(readEventQueryState(params({ sortDir: 'sideways', page: '0' })).sortDir).toBe('');
    expect(readEventQueryState(params({ sortDir: 'sideways', page: '0' })).page).toBe(1);
  });

  it('writes clean queryParams without empty values', () => {
    expect(toQueryParams({ search: '', city: 'Amman', skillId: null, page: 2 })).toEqual({
      city: 'Amman',
      page: 2,
    });
    expect(toQueryParams({ fromDate: '', toDate: '' })).toEqual({});
  });
});
