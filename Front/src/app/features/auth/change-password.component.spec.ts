import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { setValue, settle, submit, text } from '../../testing/dom';
import { authResponse } from '../../testing/factories';
import { ChangePasswordComponent } from './change-password.component';

describe('ChangePasswordComponent', () => {
  let fixture: ComponentFixture<ChangePasswordComponent>;
  let auth: { changePassword: jasmine.Spy; mustChangePassword: ReturnType<typeof signal<boolean>>; homeUrl: () => string };
  let router: Router;

  beforeEach(async () => {
    auth = { changePassword: jasmine.createSpy('changePassword'), mustChangePassword: signal(true), homeUrl: () => '/admin' };
    await TestBed.configureTestingModule({
      imports: [ChangePasswordComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: auth },
        { provide: NotificationService, useValue: jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']) },
      ],
    }).compileComponents();
    router = TestBed.inject(Router);
    spyOn(router, 'navigateByUrl').and.resolveTo(true);
    fixture = TestBed.createComponent(ChangePasswordComponent);
    await settle(fixture);
  });

  const fill = (current = 'Old!Pass123', next = 'New!Pass456', confirm = 'New!Pass456') => {
    setValue(fixture, 'input[formControlName="currentPassword"]', current);
    setValue(fixture, 'input[formControlName="newPassword"]', next);
    setValue(fixture, 'input[formControlName="confirmPassword"]', confirm);
  };

  it('explains that the admin must set a new password', () => {
    expect(text(fixture)).toContain('you must set a new password');
  });

  it('validates strength and confirmation before calling the API', async () => {
    fill('Old!Pass123', 'weak', 'weaker');
    submit(fixture);
    await settle(fixture);
    expect(auth.changePassword).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('Passwords do not match.');
  });

  it('changes the password and goes to the role home', async () => {
    auth.changePassword.and.returnValue(of(authResponse(['Admin'])));
    fill();
    submit(fixture);
    await settle(fixture);
    expect(auth.changePassword).toHaveBeenCalledWith({ currentPassword: 'Old!Pass123', newPassword: 'New!Pass456', confirmPassword: 'New!Pass456' });
    expect(router.navigateByUrl).toHaveBeenCalledWith('/admin');
  });

  it('shows the backend error', async () => {
    auth.changePassword.and.returnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { detail: 'Current password is incorrect.' } })));
    fill();
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('Current password is incorrect.');
  });
});
