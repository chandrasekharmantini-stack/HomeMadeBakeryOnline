import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { authResponse } from '../../testing/factories';
import { setValue, settle, submit, text } from '../../testing/dom';
import { RegisterComponent } from './register.component';

describe('RegisterComponent', () => {
  let fixture: ComponentFixture<RegisterComponent>;
  let auth: { register: jasmine.Spy };
  let notifier: jasmine.SpyObj<NotificationService>;
  let router: Router;

  const fill = (overrides: Partial<Record<string, string>> = {}) => {
    const v = {
      fullName: 'Asha Rao',
      email: 'asha@example.com',
      mobile: '9876543210',
      password: 'Str0ng!Pass',
      confirm: 'Str0ng!Pass',
      ...overrides,
    };
    setValue(fixture, 'input[formControlName="fullName"]', v.fullName);
    setValue(fixture, 'input[formControlName="email"]', v.email);
    setValue(fixture, 'input[formControlName="mobileNumber"]', v.mobile);
    setValue(fixture, 'input[formControlName="password"]', v.password);
    setValue(fixture, 'input[formControlName="confirmPassword"]', v.confirm);
  };

  beforeEach(async () => {
    auth = { register: jasmine.createSpy('register') };
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    await TestBed.configureTestingModule({
      imports: [RegisterComponent],
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }, { provide: NotificationService, useValue: notifier }],
    }).compileComponents();
    router = TestBed.inject(Router);
    spyOn(router, 'navigateByUrl').and.resolveTo(true);
    fixture = TestBed.createComponent(RegisterComponent);
    await settle(fixture);
  });

  it('requires every field', async () => {
    submit(fixture);
    await settle(fixture);
    const content = text(fixture);
    expect(auth.register).not.toHaveBeenCalled();
    for (const label of ['Full name is required.', 'Email is required.', 'Mobile number is required.', 'Password is required.', 'Confirm password is required.']) {
      expect(content).withContext(label).toContain(label);
    }
  });

  it('validates the Indian mobile number format', async () => {
    fill({ mobile: '1234567890' });
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('valid 10-digit Indian mobile number');
    expect(auth.register).not.toHaveBeenCalled();
  });

  it('shows password strength and rejects weak passwords', async () => {
    setValue(fixture, 'input[formControlName="password"]', 'abc');
    await settle(fixture);
    expect(text(fixture)).toContain('Weak');
    fill({ password: 'abc', confirm: 'abc' });
    submit(fixture);
    await settle(fixture);
    expect(auth.register).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('at least 8 characters');

    setValue(fixture, 'input[formControlName="password"]', 'Str0ng!Pass');
    await settle(fixture);
    expect(text(fixture)).toContain('Strong');
  });

  it('flags a confirm-password mismatch', async () => {
    fill({ confirm: 'Different1!' });
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('Passwords do not match.');
    expect(auth.register).not.toHaveBeenCalled();
  });

  it('registers with trimmed values, notifies and goes home', async () => {
    auth.register.and.returnValue(of(authResponse()));
    fill({ fullName: '  Asha Rao ', email: ' asha@example.com ', mobile: '98765 43210' });
    submit(fixture);
    await settle(fixture);

    expect(auth.register).toHaveBeenCalledWith({
      fullName: 'Asha Rao',
      email: 'asha@example.com',
      mobileNumber: '9876543210',
      password: 'Str0ng!Pass',
      confirmPassword: 'Str0ng!Pass',
    });
    expect(notifier.success).toHaveBeenCalled();
    expect(router.navigateByUrl).toHaveBeenCalledWith('/');
  });

  it('shows backend validation messages next to the fields', async () => {
    auth.register.and.returnValue(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 409,
            error: { status: 409, title: 'Conflict', detail: 'That email is already registered.' },
          }),
      ),
    );
    fill();
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('That email is already registered.');
    expect(notifier.error).toHaveBeenCalled();
  });

  it('maps API field errors (400) onto the matching controls', async () => {
    auth.register.and.returnValue(
      throwError(
        () => new HttpErrorResponse({ status: 400, error: { status: 400, errors: { email: ['Email is not a valid email address.'], mobileNumber: ['Mobile number is already registered.'] } } }),
      ),
    );
    fill();
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('Mobile number is already registered.');
    expect(notifier.error).toHaveBeenCalledWith('Please correct the highlighted fields.');
    expect(router.navigateByUrl).not.toHaveBeenCalled();
  });
});
