import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { AuthService } from '../services/auth.service';
import { adminGuard, authGuard, customerGuard, guestGuard } from './auth.guards';

describe('route guards', () => {
  let router: Router;
  const state = { url: '/cart' } as RouterStateSnapshot;
  const route = {} as ActivatedRouteSnapshot;

  function setup(user: { token: string | null; roles: string[]; mustChange?: boolean }) {
    const auth = {
      get token() {
        return user.token;
      },
      hasRole: (role: string) => user.token !== null && user.roles.includes(role),
      isAdmin: signal(user.roles.includes('Admin')),
      mustChangePassword: signal(user.mustChange ?? false),
      homeUrl: () => (user.roles.includes('Admin') ? '/admin' : '/'),
    };
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: AuthService, useValue: auth }] });
    router = TestBed.inject(Router);
  }

  const run = (guard: typeof authGuard) => TestBed.runInInjectionContext(() => guard(route, state));
  const asUrl = (result: unknown) => router.serializeUrl(result as UrlTree);

  describe('guest', () => {
    beforeEach(() => setup({ token: null, roles: [] }));

    it('authGuard redirects to login with the return URL', () => {
      expect(asUrl(run(authGuard))).toBe('/login?returnUrl=%2Fcart');
    });
    it('customerGuard and adminGuard redirect to login', () => {
      expect(asUrl(run(customerGuard))).toBe('/login?returnUrl=%2Fcart');
      expect(asUrl(run(adminGuard))).toBe('/login?returnUrl=%2Fcart');
    });
    it('guestGuard allows access', () => {
      expect(run(guestGuard)).toBeTrue();
    });
  });

  describe('customer', () => {
    beforeEach(() => setup({ token: 't', roles: ['Customer'] }));

    it('may open customer routes but not admin routes', () => {
      expect(run(authGuard)).toBeTrue();
      expect(run(customerGuard)).toBeTrue();
      expect(asUrl(run(adminGuard))).toBe('/');
    });
    it('is bounced from login/register to home', () => {
      expect(asUrl(run(guestGuard))).toBe('/');
    });
  });

  describe('admin', () => {
    beforeEach(() => setup({ token: 't', roles: ['Admin'] }));

    it('may open admin routes but is sent to the dashboard from customer routes', () => {
      expect(run(adminGuard)).toBeTrue();
      expect(asUrl(run(customerGuard))).toBe('/admin');
    });
    it('is bounced from login/register to the dashboard', () => {
      expect(asUrl(run(guestGuard))).toBe('/admin');
    });
  });

  describe('admin who must change the password', () => {
    beforeEach(() => setup({ token: 't', roles: ['Admin'], mustChange: true }));

    it('is redirected to the change-password screen instead of the admin area', () => {
      expect(asUrl(run(adminGuard))).toBe('/change-password');
    });
  });
});
