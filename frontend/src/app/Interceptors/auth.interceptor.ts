import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { environment } from '../Environments/environment';
import { SessionService } from '../Services/session.service';

/**
 * F29: attaches Authorization: Bearer <token> to our API requests only when a
 * valid session token exists. Anonymous public calls are left untouched.
 * F30: the global errorInterceptor maps ErrorResponseDto failures and clears the
 * session on 401 even when a component does not catch the error itself.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const session = inject(SessionService);
  const target = new URL(request.url, typeof document !== 'undefined' ? document.baseURI : 'http://localhost/');
  const base = new URL(environment.apiBaseUrl, typeof document !== 'undefined' ? document.baseURI : 'http://localhost/');
  const root = base.pathname.replace(/\/$/, '');
  const isOurApi =
    target.origin === base.origin &&
    (target.pathname === root || target.pathname.startsWith(`${root}/`));
  const token = isOurApi ? session.accessToken() : null;
  const outgoing = token
    ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : request;
  return next(outgoing);
};
