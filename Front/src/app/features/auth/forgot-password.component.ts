import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage } from '../../shared/utils/form-utils';

@Component({
  selector: 'app-forgot-password',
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
        <h1>Forgot your password?</h1>
        <p class="muted">Enter your email and we'll send you a link to reset it.</p>

        @if (sentMessage()) {
          <div class="alert alert-success" role="status"><mat-icon>mark_email_read</mat-icon>{{ sentMessage() }}</div>
        } @else {
          @if (formError()) {
            <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
          }
          <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label>Email</mat-label>
              <input matInput type="email" formControlName="email" autocomplete="email" />
              @if (form.controls.email.invalid) {
                <mat-error>{{ err(form.controls.email, 'Email') }}</mat-error>
              }
            </mat-form-field>
            <button mat-flat-button type="submit" class="full" [disabled]="loading()">
              @if (loading()) {
                <mat-spinner [diameter]="20" />
              } @else {
                Send reset link
              }
            </button>
          </form>
        }
        <p class="switch"><a routerLink="/login">Back to login</a></p>
      </div>
    </div>
  `,
  styles: `
    .full {
      width: 100%;
      height: 48px;
    }
  `,
})
export class ForgotPasswordComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly err = errorMessage;
  protected readonly loading = signal(false);
  protected readonly formError = signal('');
  protected readonly sentMessage = signal('');

  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
  });

  protected submit(): void {
    this.formError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading.set(true);
    this.auth
      .forgotPassword(this.form.getRawValue().email.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.loading.set(false);
          this.sentMessage.set(response.message);
          this.notifier.success('Check your inbox for the reset link.');
        },
        error: (error: unknown) => {
          this.loading.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(error));
          this.formError.set(unmatched.length ? unmatched.join(' ') : apiErrorMessage(error));
        },
      });
  }
}
