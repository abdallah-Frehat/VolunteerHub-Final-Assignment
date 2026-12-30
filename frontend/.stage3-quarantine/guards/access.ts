import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Role } from '../models/api.models';
import { Session } from '../services/session';

export const authGuard: CanActivateFn = (_route, state) => {
  const session = inject(Session); const router = inject(Router);
  return session.accessToken() ? true : router.createUrlTree(['/auth/login'], { queryParams: { returnUrl: state.url } });
};

export function roleGuard(...roles: Role[]): CanActivateFn {
  return (_route, state) => {
    const session = inject(Session); const router = inject(Router);
    if (!session.accessToken()) return router.createUrlTree(['/auth/login'], { queryParams: { returnUrl: state.url } });
    return roles.includes(session.role()!) ? true : router.createUrlTree(['/forbidden']);
  };
}
