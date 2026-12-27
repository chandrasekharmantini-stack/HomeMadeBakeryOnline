import { Route } from '@angular/router';
import { adminGuard, customerGuard, guestGuard } from './core/guards/auth.guards';
import { routes } from './app.routes';

describe('route configuration', () => {
  const shell = (path: string) => routes.find((r) => r.path === path) as Route;
  const child = (path: string) => shell('').children!.find((r) => r.path === path) as Route;

  it('protects the whole admin area with the admin guard', () => {
    const admin = shell('admin');
    expect(admin.canActivate).toContain(adminGuard);
    expect(admin.canActivateChild).toContain(adminGuard);
    expect(admin.children!.length).toBeGreaterThanOrEqual(6);
  });

  it('protects customer-only pages with the customer guard', () => {
    for (const path of ['cart', 'checkout', 'addresses', 'orders', 'orders/:id']) {
      expect(child(path).canActivate).withContext(path).toContain(customerGuard);
    }
  });

  it('keeps the catalogue public and login/register for guests', () => {
    for (const path of ['', 'shop', 'shop/:id', 'about', 'contact']) {
      expect(child(path).canActivate).withContext(path).toBeUndefined();
    }
    expect(child('login').canActivate).toContain(guestGuard);
    expect(child('register').canActivate).toContain(guestGuard);
  });

  it('never exposes admin screens under the customer shell', () => {
    const paths = shell('').children!.map((r) => r.path);
    expect(paths.filter((p) => p?.startsWith('admin'))).toEqual([]);
  });
});
