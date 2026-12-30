import { OperatorFunction, catchError, map, of, startWith } from 'rxjs';
import { ApiErrorInfo, ErrorService } from '../Services/error.service';

/** F37: the loading / content / error branches every data screen renders. */
export type LoadState<T> =
  | { status: 'loading' }
  | { status: 'ready'; data: T }
  | { status: 'error'; info: ApiErrorInfo };

export function toLoadState<T>(errors: ErrorService): OperatorFunction<T, LoadState<T>> {
  return (source) =>
    source.pipe(
      map((data): LoadState<T> => ({ status: 'ready', data })),
      catchError((error: unknown) =>
        of<LoadState<T>>({ status: 'error', info: errors.report(error) }),
      ),
      startWith<LoadState<T>>({ status: 'loading' }),
    );
}
