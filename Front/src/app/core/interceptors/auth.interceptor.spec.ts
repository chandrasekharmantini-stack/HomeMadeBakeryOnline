import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { authResponse } from '../../testing/factories';
import { AuthService } from '../services/auth.service';
import { NotificationService } from '../services/notification.service';
import { authInterceptor } from './auth.interceptor';

describe('authInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  let auth: AuthService;
  let notifier: jasmine.SpyObj<NotificationService>;

  beforeEach(() => {
    localStorage.clear();
    notifier = jasmine.createSpyObj('NotificationService', ['info', 'success', 'error']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: NotificationService, useValue: notifier },
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => localStorage.clear());

  function signIn(): void {
    auth.login({ email: 'a@b.com', password: 'x' }).subscribe();
    controller.expectOne(`${environment.apiBaseUrl}/api/auth/login`).flush(authResponse());
  }

  it('adds the bearer token to API requests when signed in', () => {
    signIn();
    http.get(`${environment.apiBaseUrl}/api/cart`).subscribe();
    expect(controller.expectOne(`${environment.apiBaseUrl}/api/cart`).request.headers.get('Authorization')).toBe('Bearer test-token');
  });

  it('does not attach a token to the login call or to other origins', () => {
    signIn();
    http.post(`${environment.apiBaseUrl}/api/auth/login`, {}).subscribe();
    expect(controller.expectOne(`${environment.apiBaseUrl}/api/auth/login`).request.headers.has('Authorization')).toBeFalse();

    http.get('https://example.com/data').subscribe();
    expect(controller.expectOne('https://example.com/data').request.headers.has('Authorization')).toBeFalse();
  });

  it('sends no Authorization header for guests', () => {
    http.get(`${environment.apiBaseUrl}/api/products`).subscribe();
    expect(controller.expectOne(`${environment.apiBaseUrl}/api/products`).request.headers.has('Authorization')).toBeFalse();
  });

  it('signs the user out when the API answers 401 (expired or revoked token)', () => {
    signIn();
    spyOn(auth, 'handleSessionExpired');
    http.get(`${environment.apiBaseUrl}/api/orders`).subscribe({ error: () => undefined });
    controller.expectOne(`${environment.apiBaseUrl}/api/orders`).flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    expect(auth.handleSessionExpired).toHaveBeenCalled();
  });

  it('does not treat a failed login (401) as an expired session', () => {
    spyOn(auth, 'handleSessionExpired');
    http.post(`${environment.apiBaseUrl}/api/auth/login`, {}).subscribe({ error: () => undefined });
    controller
      .expectOne(`${environment.apiBaseUrl}/api/auth/login`)
      .flush({ detail: 'Invalid credentials' }, { status: 401, statusText: 'Unauthorized' });
    expect(auth.handleSessionExpired).not.toHaveBeenCalled();
  });

  it('reports 403 responses to the user', () => {
    signIn();
    http.get(`${environment.apiBaseUrl}/api/admin/dashboard`).subscribe({ error: () => undefined });
    controller.expectOne(`${environment.apiBaseUrl}/api/admin/dashboard`).flush({}, { status: 403, statusText: 'Forbidden' });
    expect(notifier.error).toHaveBeenCalledWith(jasmine.stringContaining('permission'));
  });
});
