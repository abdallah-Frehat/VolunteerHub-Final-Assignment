import { ParamMap } from '@angular/router';
import { QueryRecord } from '../Models/common.models';
import { EventQuery, SortDirection } from '../Models/event.models';

/** F25: typed conversions between URL route/query parameters and application state. */
export interface EventQueryState {
  search: string;
  city: string;
  skillId: number | null;
  fromDate: string;
  toDate: string;
  sortBy: string;
  sortDir: SortDirection | '';
  page: number;
  pageSize: number;
}

export const DEFAULT_EVENT_QUERY: EventQueryState = {
  search: '',
  city: '',
  skillId: null,
  fromDate: '',
  toDate: '',
  sortBy: '',
  sortDir: '',
  page: 1,
  pageSize: 10,
};

export function stringParam(params: ParamMap, name: string): string {
  return (params.get(name) ?? '').trim();
}

export function optionalIntParam(params: ParamMap, name: string): number | null {
  const raw = params.get(name);
  if (raw === null || !/^\d+$/.test(raw.trim())) return null;
  const value = Number(raw);
  return Number.isSafeInteger(value) && value > 0 ? value : null;
}

export function positiveIntParam(params: ParamMap, name: string, fallback: number): number {
  return optionalIntParam(params, name) ?? fallback;
}

/** Reads a real yyyy-MM-dd calendar date, or '' for anything else. */
export function dateParam(params: ParamMap, name: string): string {
  const raw = stringParam(params, name);
  const time = /^\d{4}-\d{2}-\d{2}$/.test(raw) ? Date.parse(`${raw}T00:00:00Z`) : NaN;
  // Some engines roll 2027-02-30 over to March, so compare the date that was understood.
  return !Number.isNaN(time) && new Date(time).toISOString().startsWith(raw) ? raw : '';
}

/** Reads a positive integer :id segment, or null for malformed/missing ids. */
export function readRouteId(params: ParamMap, name = 'id'): number | null {
  return optionalIntParam(params, name);
}

export function readEventQueryState(params: ParamMap): EventQueryState {
  const rawDir = stringParam(params, 'sortDir').toLowerCase();
  const sortDir: SortDirection | '' = rawDir === 'asc' || rawDir === 'desc' ? rawDir : '';
  return {
    search: stringParam(params, 'search'),
    city: stringParam(params, 'city'),
    skillId: optionalIntParam(params, 'skillId'),
    fromDate: stringParam(params, 'fromDate'),
    toDate: stringParam(params, 'toDate'),
    sortBy: stringParam(params, 'sortBy'),
    sortDir,
    page: positiveIntParam(params, 'page', DEFAULT_EVENT_QUERY.page),
    pageSize: positiveIntParam(params, 'pageSize', DEFAULT_EVENT_QUERY.pageSize),
  };
}

/** Converts URL state into the exact query names accepted by GET /api/events. */
export function toBackendEventQuery(state: EventQueryState): EventQuery {
  return {
    page: state.page,
    pageSize: state.pageSize,
    search: state.search || undefined,
    city: state.city || undefined,
    skillId: state.skillId ?? undefined,
    fromDate: state.fromDate || undefined,
    toDate: state.toDate || undefined,
    sortBy: state.sortBy || undefined,
    sortDir: state.sortDir || undefined,
  };
}

/** Converts state into Router.navigate queryParams (omits empty values so URLs stay clean). */
export function toQueryParams(state: Partial<EventQueryState>): QueryRecord {
  const result: QueryRecord = {};
  for (const [key, value] of Object.entries(state)) {
    if (value === null || value === undefined || value === '') continue;
    result[key] = value;
  }
  return result;
}
