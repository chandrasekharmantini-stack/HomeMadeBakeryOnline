import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { authResponse } from '../../testing/factories';
import { AuthService, SESSION_STORAGE_KEY } from './auth.service';
import { NotificationService } from './notification.service';

describe('AuthService', () => {
  const api = `${environment.apiBaseUrl}/api/auth`;
  let http: HttpTestingController;
  let notifier: jasmine.SpyObj<NotificationService>;
  let router: Router;

  function create(): AuthService {
    notifier = jasmine.createSpyObj('NotificationService', ['info', 'success', 'error']);
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: NotificationService, useValue: notifier }],
    });
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
    return TestBed.inject(AuthService);
  }

  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('login stores the session and exposes the user and roles', () => {
    const auth = create();
    auth.login({ email: 'a@b.com', password: 'x' }).subscribe();
    const req = http.expectOne(`${api}/login`);
    expect(req.request.method).toBe('POST');
    req.flush(authResponse(['Customer']));

    expect(auth.isLoggedIn()).toBeTrue();
    expect(auth.isCustomer()).toBeTrue();
    expect(auth.isAdmin()).toBeFalse();
    expect(auth.token).toBe('test-token');
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toContain('test-token');
    expect(auth.homeUrl()).toBe('/');
  });

  it('sends admins to the admin area', () => {
    const auth = create();
    auth.login({ email: 'a@b.com', password: 'x' }).subscribe();
    http.expectOne(`${api}/login`).flush(authResponse(['Admin']));
    expect(auth.homeUrl()).toBe('/admin');
  });

  it('register posts the form and signs the new customer in', () => {
    const auth = create();
    auth
      .register({ fullName: 'Asha', email: 'a@b.com', mobileNumber: '9876543210', password: 'Abcdef1!', confirmPassword: 'Abcdef1!' })
      .subscribe();
    const req = http.expectOne(`${api}/register`);
    expect(req.request.body.mobileNumber).toBe('9876543210');
    req.flush(authResponse());
    expect(auth.isLoggedIn()).toBeTrue();
  });

  it('logout revokes the token on the server and clears the session', () => {
    const auth = create();
    auth.login({ email: 'a@b.com', password: 'x' }).subscribe();
    http.expectOne(`${api}/login`).flush(authResponse());

    auth.logout();
    http.expectOne(`${api}/logout`).flush(null, { status: 204, statusText: 'No Content' });

    expect(auth.isLoggedIn()).toBeFalse();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });

  it('restores a valid stored session and ignores an expired one', () => {
    localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify({ ...authResponse(), user: authResponse().user }));
    expect(create().isLoggedIn()).toBeTrue();

    TestBed.resetTestingModule();
    localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(authResponse(['Customer'], -5)));
    const auth = create();
    expect(auth.isLoggedIn()).toBeFalse();
    expect(auth.token).toBeNull();
  });

  it('signs the user out automatically when the token expires', fakeAsync(() => {
    const auth = create();
    auth.login({ email: 'a@b.com', password: 'x' }).subscribe();
    http.expectOne(`${api}/login`).flush(authResponse(['Customer'], 1));
    expect(auth.isLoggedIn()).toBeTrue();

    tick(61_000);

    expect(auth.isLoggedIn()).toBeFalse();
    expect(notifier.info).toHaveBeenCalledWith(jasmine.stringContaining('expired'));
    expect(router.navigate).toHaveBeenCalledWith(['/login'], jasmine.anything());
  }));

  it('forgot and reset password call the documented endpoints', () => {
    const auth = create();
    auth.forgotPassword('a@b.com').subscribe();
    expect(http.expectOne(`${api}/forgot-password`).request.body).toEqual({ email: 'a@b.com' });

    auth.resetPassword({ email: 'a@b.com', token: 't', newPassword: 'Abcdef1!', confirmPassword: 'Abcdef1!' }).subscribe();
    expect(http.expectOne(`${api}/reset-password`).request.body.token).toBe('t');
  });
});
