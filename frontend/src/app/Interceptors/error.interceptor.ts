import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { environment } from '../Environments/environment';
import { ErrorService } from '../Services/error.service';

/**
 * F30: global API error mapping following the Dalil Academy LMS with Toast pattern.
 * Every failed call to our API passes through ErrorService.report so the backend
 * ErrorResponseDto message, recovery action, toast and 401 session cleanup apply
 * even when a component does not handle the error itself.
 */
export const errorInterceptor: HttpInterceptorFn = (request, next) => {
  const target = new URL(request.url, typeof document !== 'undefined' ? document.baseURI : 'http://localhost/');
  const base = new URL(environment.apiBaseUrl, typeof document !== 'undefined' ? document.baseURI : 'http://localhost/');
  const root = base.pathname.replace(/\/$/, '');
  const isOurApi =
    target.origin === base.origin &&
    (target.pathname === root || target.pathname.startsWith(`${root}/`));

  if (!isOurApi) return next(request);

  const errors = inject(ErrorService);
  return next(request).pipe(
    catchError((error: unknown) => {
      errors.report(error instanceof HttpErrorResponse ? error : error);
      return throwError(() => error);
    }),
  );
};
