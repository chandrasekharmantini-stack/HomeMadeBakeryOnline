import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { authResponse } from '../../testing/factories';
import { setValue, settle, submit, text } from '../../testing/dom';
import { LoginComponent, safeReturnUrl } from './login.component';

describe('LoginComponent', () => {
  let fixture: ComponentFixture<LoginComponent>;
  let auth: { login: jasmine.Spy; isAdmin: ReturnType<typeof signal<boolean>>; mustChangePassword: ReturnType<typeof signal<boolean>> };
  let notifier: jasmine.SpyObj<NotificationService>;
  let router: Router;

  beforeEach(async () => {
    auth = { login: jasmine.createSpy('login'), isAdmin: signal(false), mustChangePassword: signal(false) };
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }, { provide: NotificationService, useValue: notifier }],
    }).compileComponents();
    router = TestBed.inject(Router);
    spyOn(router, 'navigateByUrl').and.resolveTo(true);
    fixture = TestBed.createComponent(LoginComponent);
    await settle(fixture);
  });

  it('shows the form with forgot-password and registration links', () => {
    const content = text(fixture);
    expect(content).toContain('Forgot password?');
    expect(content).toContain('Create an account');
    expect(fixture.nativeElement.querySelector('a[href="/forgot-password"]')).toBeTruthy();
    expect(fixture.nativeElement.querySelector('a[href="/register"]')).toBeTruthy();
  });

  it('validates required fields and does not call the API', async () => {
    submit(fixture);
    await settle(fixture);
    expect(auth.login).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('Email is required.');
    expect(text(fixture)).toContain('Password is required.');
  });

  it('rejects an invalid email address', async () => {
    setValue(fixture, 'input[type="email"]', 'not-an-email');
    setValue(fixture, 'input[autocomplete="current-password"]', 'secret');
    submit(fixture);
    await settle(fixture);
    expect(auth.login).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('Enter a valid email address.');
  });

  it('signs in and returns to the requested page', async () => {
    auth.login.and.returnValue(of(authResponse(['Customer'])));
    fixture.componentRef.setInput('returnUrl', '/checkout');
    setValue(fixture, 'input[type="email"]', 'asha@example.com');
    setValue(fixture, 'input[autocomplete="current-password"]', 'Secret1!');
    submit(fixture);
    await settle(fixture);

    expect(auth.login).toHaveBeenCalledWith({ email: 'asha@example.com', password: 'Secret1!' });
    expect(router.navigateByUrl).toHaveBeenCalledWith('/checkout');
    expect(notifier.success).toHaveBeenCalled();
  });

  it('sends an admin who must change the password to the change-password screen', async () => {
    auth.login.and.returnValue(of(authResponse(['Admin'])));
    auth.isAdmin.set(true);
    auth.mustChangePassword.set(true);
    setValue(fixture, 'input[type="email"]', 'admin@example.com');
    setValue(fixture, 'input[autocomplete="current-password"]', 'Secret1!');
    submit(fixture);
    await settle(fixture);
    expect(router.navigateByUrl).toHaveBeenCalledWith('/change-password');
  });

  it('shows the backend message when credentials are rejected', async () => {
    auth.login.and.returnValue(
      throwError(() => new HttpErrorResponse({ status: 401, error: { status: 401, title: 'Authentication failed', detail: 'Invalid email or password.' } })),
    );
    setValue(fixture, 'input[type="email"]', 'asha@example.com');
    setValue(fixture, 'input[autocomplete="current-password"]', 'wrong');
    submit(fixture);
    await settle(fixture);

    expect(text(fixture)).toContain('Invalid email or password.');
    expect(notifier.error).toHaveBeenCalledWith('Invalid email or password.');
    expect(router.navigateByUrl).not.toHaveBeenCalled();
  });

  it('explains rate limiting', async () => {
    auth.login.and.returnValue(throwError(() => new HttpErrorResponse({ status: 429 })));
    setValue(fixture, 'input[type="email"]', 'asha@example.com');
    setValue(fixture, 'input[autocomplete="current-password"]', 'x');
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('Too many attempts');
  });
});

describe('safeReturnUrl', () => {
  it('only allows same-site paths that fit the role', () => {
    expect(safeReturnUrl('/orders', false)).toBe('/orders');
    expect(safeReturnUrl('https://evil.example', false)).toBe('/');
    expect(safeReturnUrl('//evil.example', false)).toBe('/');
    expect(safeReturnUrl('/admin/orders', false)).toBe('/');
    expect(safeReturnUrl('/orders', true)).toBe('/admin');
    expect(safeReturnUrl('/admin/orders', true)).toBe('/admin/orders');
    expect(safeReturnUrl(undefined, true)).toBe('/admin');
  });
});
