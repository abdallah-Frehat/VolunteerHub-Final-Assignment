import { inject } from '@angular/core';
import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { environment } from '../../environments/environment';
import { Session } from '../services/session';
import { Notices } from '../services/notices';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const session = inject(Session);
  const router = inject(Router);
  const notices = inject(Notices);
  const target = new URL(request.url, document.baseURI);
  const base = new URL(environment.apiBaseUrl, document.baseURI);
  const root = base.pathname.replace(/\/$/, '');
  const ours = target.origin === base.origin && (target.pathname === root || target.pathname.startsWith(`${root}/`));
  const token = ours ? session.accessToken() : null;
  const outgoing = token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;
  return next(outgoing).pipe(catchError((error: unknown) => {
    if (ours && token && error instanceof HttpErrorResponse && error.status === 401 && session.user()?.token === token) {
      session.clear(); notices.show('Your session expired. Please sign in again.', 'error');
      void router.navigate(['/auth/login'], { queryParams: { returnUrl: router.url } });
    }
    return throwError(() => error);
  }));
};
