import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Role } from '../Models';
import { SessionService } from '../Services/session.service';

/** F31: requires an authenticated session with one of the permitted backend roles. */
export function roleGuard(...roles: Role[]): CanActivateFn {
  return (_route, state) => {
    const session = inject(SessionService);
    const router = inject(Router);
    if (!session.accessToken()) {
      return router.createUrlTree(['/auth/login'], { queryParams: { returnUrl: state.url } });
    }
    const role = session.role();
    return role && roles.includes(role)
      ? true
      : router.createUrlTree(['/access-denied'], { queryParams: { required: roles.join(',') } });
  };
}
