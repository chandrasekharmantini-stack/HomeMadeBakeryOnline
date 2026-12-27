import { Component, DestroyRef, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage, matchFieldsValidator, passwordStrengthValidator } from '../../shared/utils/form-utils';

/** Landing page for the link in the reset email: `/reset-password?email=…&token=…`. */
@Component({
  selector: 'app-reset-password',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
  ],
  template: `
    <div class="auth-wrap">
      <div class="auth-card">
        <img class="auth-logo" src="logo.svg" alt="" width="64" height="64" />
        <h1>Choose a new password</h1>

        @if (!email() || !token()) {
          <div class="alert alert-error" role="alert">
            <mat-icon>error_outline</mat-icon>
            This reset link is incomplete or invalid. Please request a new one.
          </div>
          <p class="switch"><a routerLink="/forgot-password">Request a new link</a></p>
        } @else {
          <p class="muted">Resetting password for <strong>{{ email() }}</strong></p>
          @if (formError()) {
            <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
          }
          <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label>New password</mat-label>
              <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
              <mat-hint>8+ characters with upper, lower, digit and special character</mat-hint>
              @if (form.controls.newPassword.invalid) {
                <mat-error>{{ err(form.controls.newPassword, 'Password') }}</mat-error>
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
                Reset password
              }
            </button>
          </form>
        }
      </div>
    </div>
  `,
  styles: `
    .full {
      width: 100%;
      height: 48px;
      margin-top: 1rem;
    }
  `,
})
export class ResetPasswordComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly email = input<string>();
  readonly token = input<string>();

  protected readonly err = errorMessage;
  protected readonly loading = signal(false);
  protected readonly formError = signal('');

  protected readonly form = this.fb.nonNullable.group(
    {
      newPassword: ['', [Validators.required, passwordStrengthValidator()]],
      confirmPassword: ['', [Validators.required]],
    },
    { validators: [matchFieldsValidator('newPassword', 'confirmPassword')] },
  );

  protected submit(): void {
    this.formError.set('');
    if (this.form.invalid || !this.email() || !this.token()) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading.set(true);
    this.auth
      .resetPassword({ email: this.email()!, token: this.token()!, ...this.form.getRawValue() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.loading.set(false);
          this.notifier.success('Your password has been reset. Please sign in.');
          void this.router.navigate(['/login']);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(error));
          this.formError.set(unmatched.length ? unmatched.join(' ') : apiErrorMessage(error, 'The reset link may have expired.'));
        },
      });
  }
}
