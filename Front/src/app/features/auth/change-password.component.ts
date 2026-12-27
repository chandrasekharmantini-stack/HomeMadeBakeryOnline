import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage, matchFieldsValidator, passwordStrengthValidator } from '../../shared/utils/form-utils';

@Component({
  selector: 'app-change-password',
  imports: [ReactiveFormsModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  template: `
    <div class="auth-wrap">
      <div class="auth-card">
        <img class="auth-logo" src="logo.svg" alt="" width="64" height="64" />
        <h1>Change your password</h1>
        @if (auth.mustChangePassword()) {
          <div class="alert alert-warn" role="status">
            <mat-icon>lock_reset</mat-icon>
            For security you must set a new password before using the admin console.
          </div>
        }
        @if (formError()) {
          <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
        }
        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label>Current password</mat-label>
            <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
            @if (form.controls.currentPassword.invalid) {
              <mat-error>{{ err(form.controls.currentPassword, 'Current password') }}</mat-error>
            }
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>New password</mat-label>
            <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
            <mat-hint>8+ characters with upper, lower, digit and special character</mat-hint>
            @if (form.controls.newPassword.invalid) {
              <mat-error>{{ err(form.controls.newPassword, 'New password') }}</mat-error>
            }
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Confirm new password</mat-label>
            <input matInput type="password" formControlName="confirmPassword" autocomplete="new-password" />
            @if (form.controls.confirmPassword.invalid) {
              <mat-error>{{ err(form.controls.confirmPassword, 'Confirm password') }}</mat-error>
            }
          </mat-form-field>
          <button mat-flat-button type="submit" class="full" [disabled]="loading()">
            @if (loading()) {
              <mat-spinner [diameter]="20" />
            } @else {
              Change password
            }
          </button>
        </form>
      </div>
    </div>
  `,
  styles: `
    .full {
      width: 100%;
      height: 48px;
      margin-top: 1rem;
    }
    .alert {
      margin-bottom: 1rem;
    }
  `,
})
export class ChangePasswordComponent {
  private readonly fb = inject(FormBuilder);
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly err = errorMessage;
  protected readonly loading = signal(false);
  protected readonly formError = signal('');

  protected readonly form = this.fb.nonNullable.group(
    {
      currentPassword: ['', [Validators.required]],
      newPassword: ['', [Validators.required, passwordStrengthValidator()]],
      confirmPassword: ['', [Validators.required]],
    },
    { validators: [matchFieldsValidator('newPassword', 'confirmPassword')] },
  );

  protected submit(): void {
    this.formError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading.set(true);
    this.auth
      .changePassword(this.form.getRawValue())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.loading.set(false);
          this.notifier.success('Your password has been changed.');
          void this.router.navigateByUrl(this.auth.homeUrl());
        },
        error: (e: unknown) => {
          this.loading.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(e));
          this.formError.set(unmatched.length ? unmatched.join(' ') : asProblem(e)?.errors ? '' : apiErrorMessage(e, 'Could not change the password.'));
        },
      });
  }
}
