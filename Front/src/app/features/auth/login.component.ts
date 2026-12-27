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
import { asProblem, apiErrorMessage } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage } from '../../shared/utils/form-utils';

/** Only same-site, role-appropriate return URLs are honoured (prevents open redirects). */
export function safeReturnUrl(returnUrl: string | null | undefined, isAdmin: boolean): string {
  const home = isAdmin ? '/admin' : '/';
  if (!returnUrl || !returnUrl.startsWith('/') || returnUrl.startsWith('//') || returnUrl.startsWith('/login')) return home;
  const adminArea = returnUrl.startsWith('/admin');
  return adminArea === isAdmin ? returnUrl : home;
}

@Component({
  selector: 'app-login',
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
        <h1>Welcome back</h1>
        <p class="muted">Sign in to order your favourite homemade bakes.</p>

        @if (formError()) {
          <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
        }

        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label>Email</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="username" />
            <mat-icon matPrefix>mail</mat-icon>
            @if (form.controls.email.invalid) {
              <mat-error>{{ err(form.controls.email, 'Email') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Password</mat-label>
            <input matInput [type]="hide() ? 'password' : 'text'" formControlName="password" autocomplete="current-password" />
            <button
              mat-icon-button
              matSuffix
              type="button"
              [attr.aria-label]="hide() ? 'Show password' : 'Hide password'"
              (click)="hide.set(!hide())"
            >
              <mat-icon>{{ hide() ? 'visibility' : 'visibility_off' }}</mat-icon>
            </button>
            @if (form.controls.password.invalid) {
              <mat-error>{{ err(form.controls.password, 'Password') }}</mat-error>
            }
          </mat-form-field>

          <div class="row forgot">
            <span class="spacer"></span>
            <a routerLink="/forgot-password">Forgot password?</a>
          </div>

          <button mat-flat-button type="submit" class="full" [disabled]="loading()">
            @if (loading()) {
              <mat-spinner [diameter]="20" />
            } @else {
              Login
            }
          </button>
        </form>

        <p class="switch">New here? <a routerLink="/register">Create an account</a></p>
      </div>
    </div>
  `,
  styles: `
    .full {
      width: 100%;
      height: 48px;
    }
    .forgot {
      margin: -0.5rem 0 1rem;
      font-size: 0.875rem;
    }
  `,
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly returnUrl = input<string>();

  protected readonly err = errorMessage;
  protected readonly hide = signal(true);
  protected readonly loading = signal(false);
  protected readonly formError = signal('');

  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });

  protected submit(): void {
    this.formError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading.set(true);
    this.auth
      .login(this.form.getRawValue())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.loading.set(false);
          this.notifier.success(`Welcome back, ${response.user.fullName.split(' ')[0]}!`);
          const target = this.auth.mustChangePassword() ? '/change-password' : safeReturnUrl(this.returnUrl(), this.auth.isAdmin());
          void this.router.navigateByUrl(target);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(error));
          const message = unmatched.length ? unmatched.join(' ') : apiErrorMessage(error, 'Login failed. Please try again.');
          this.formError.set(message);
          this.notifier.error(message);
        },
      });
  }
}
