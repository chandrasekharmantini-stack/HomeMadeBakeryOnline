import { inject } from '@angular/core';
import { CanActivateFn, Router, UrlTree } from '@angular/router';
import { AuthService } from '../services/auth.service';

function toLogin(router: Router, returnUrl: string): UrlTree {
  return router.createUrlTree(['/login'], { queryParams: { returnUrl } });
}

/** Any signed-in user. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.token ? true : toLogin(inject(Router), state.url);
};

/** Admin only. Signed-in customers are sent home; guests to login; a seeded admin must change the password first. */
export const adminGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.token) return toLogin(router, state.url);
  if (!auth.hasRole('Admin')) return router.createUrlTree(['/']);
  return auth.mustChangePassword() ? router.createUrlTree(['/change-password']) : true;
};

/** Customer only. Admins are sent to their dashboard; guests to login. */
export const customerGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.token) return toLogin(router, state.url);
  if (auth.hasRole('Customer')) return true;
  return router.createUrlTree(['/admin']);
};

/** Login/registration pages are for guests; signed-in users go to their home. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.token ? inject(Router).createUrlTree([auth.homeUrl()]) : true;
};
