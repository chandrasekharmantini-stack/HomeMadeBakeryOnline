import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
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
import {
  applyServerErrors,
  errorMessage,
  indianMobileValidator,
  matchFieldsValidator,
  noWhitespaceOnly,
  passwordStrengthValidator,
} from '../../shared/utils/form-utils';

@Component({
  selector: 'app-register',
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
        <h1>Create your account</h1>
        <p class="muted">Join us to order fresh homemade biscuits and cakes.</p>

        @if (formError()) {
          <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
        }

        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label>Full name</mat-label>
            <input matInput formControlName="fullName" autocomplete="name" maxlength="100" />
            @if (form.controls.fullName.invalid) {
              <mat-error>{{ err(form.controls.fullName, 'Full name') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Email</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="email" />
            @if (form.controls.email.invalid) {
              <mat-error>{{ err(form.controls.email, 'Email') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Mobile number</mat-label>
            <span matTextPrefix>+91&nbsp;</span>
            <input matInput type="tel" formControlName="mobileNumber" autocomplete="tel-national" inputmode="numeric" />
            <mat-hint>10-digit Indian mobile number</mat-hint>
            @if (form.controls.mobileNumber.invalid) {
              <mat-error>{{ err(form.controls.mobileNumber, 'Mobile number') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Password</mat-label>
            <input matInput [type]="hide() ? 'password' : 'text'" formControlName="password" autocomplete="new-password" />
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

          <div class="strength" aria-live="polite">
            <div class="meter"><span [style.width.%]="strength().percent" [class]="strength().level"></span></div>
            <small>Password strength: <strong>{{ strength().label }}</strong></small>
            <ul>
              @for (rule of strength().rules; track rule.label) {
                <li [class.ok]="rule.ok">
                  <mat-icon aria-hidden="true">{{ rule.ok ? 'check_circle' : 'radio_button_unchecked' }}</mat-icon>
                  {{ rule.label }}
                </li>
              }
            </ul>
          </div>

          <mat-form-field appearance="outline">
            <mat-label>Confirm password</mat-label>
            <input matInput [type]="hide() ? 'password' : 'text'" formControlName="confirmPassword" autocomplete="new-password" />
            @if (form.controls.confirmPassword.invalid) {
              <mat-error>{{ err(form.controls.confirmPassword, 'Confirm password') }}</mat-error>
            }
          </mat-form-field>

          <button mat-flat-button type="submit" class="full" [disabled]="loading()">
            @if (loading()) {
              <mat-spinner [diameter]="20" />
            } @else {
              Register
            }
          </button>
        </form>

        <p class="switch">Already have an account? <a routerLink="/login">Login</a></p>
      </div>
    </div>
  `,
  styles: `
    .full {
      width: 100%;
      height: 48px;
    }
    .strength {
      margin: -0.5rem 0 1rem;
      font-size: 0.8rem;
      ul {
        list-style: none;
        margin: 0.4rem 0 0;
        padding: 0;
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: 0.15rem 0.5rem;
      }
      li {
        display: flex;
        align-items: center;
        gap: 0.25rem;
        color: #8a6b55;
        &.ok {
          color: var(--bk-success);
        }
        mat-icon {
          font-size: 16px;
          width: 16px;
          height: 16px;
        }
      }
    }
    .meter {
      height: 6px;
      border-radius: 999px;
      background: #eadfcf;
      overflow: hidden;
      margin-bottom: 0.3rem;
      span {
        display: block;
        height: 100%;
        transition: width 0.2s;
        &.weak {
          background: var(--bk-danger);
        }
        &.fair {
          background: #e0a000;
        }
        &.strong {
          background: var(--bk-success);
        }
      }
    }
  `,
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly err = errorMessage;
  protected readonly hide = signal(true);
  protected readonly loading = signal(false);
  protected readonly formError = signal('');

  protected readonly form = this.fb.nonNullable.group(
    {
      fullName: ['', [Validators.required, noWhitespaceOnly, Validators.maxLength(100)]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
      mobileNumber: ['', [Validators.required, indianMobileValidator()]],
      password: ['', [Validators.required, passwordStrengthValidator(), Validators.maxLength(128)]],
      confirmPassword: ['', [Validators.required]],
    },
    { validators: [matchFieldsValidator('password', 'confirmPassword')] },
  );

  private readonly password = toSignal(this.form.controls.password.valueChanges, { initialValue: '' });

  protected readonly strength = computed(() => {
    const value = this.password();
    const rules = [
      { label: '8+ characters', ok: value.length >= 8 },
      { label: 'Uppercase letter', ok: /[A-Z]/.test(value) },
      { label: 'Lowercase letter', ok: /[a-z]/.test(value) },
      { label: 'A digit', ok: /\d/.test(value) },
      { label: 'Special character', ok: /[^a-zA-Z0-9]/.test(value) },
    ];
    const passed = rules.filter((r) => r.ok).length;
    const level = passed <= 2 ? 'weak' : passed < 5 ? 'fair' : 'strong';
    const label = !value ? '—' : level === 'weak' ? 'Weak' : level === 'fair' ? 'Fair' : 'Strong';
    return { rules, level, label, percent: value ? (passed / rules.length) * 100 : 0 };
  });

  protected submit(): void {
    this.formError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const raw = this.form.getRawValue();
    this.loading.set(true);
    this.auth
      .register({ ...raw, fullName: raw.fullName.trim(), email: raw.email.trim(), mobileNumber: raw.mobileNumber.replace(/[\s-]/g, '') })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.loading.set(false);
          this.notifier.success(`Welcome, ${response.user.fullName.split(' ')[0]}! Your account has been created.`);
          void this.router.navigateByUrl('/');
        },
        error: (error: unknown) => {
          this.loading.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(error));
          const message = unmatched.length
            ? unmatched.join(' ')
            : apiErrorMessage(error, 'We could not create your account. Please try again.');
          if (unmatched.length || !asProblem(error)?.errors) this.formError.set(message);
          this.notifier.error(asProblem(error)?.errors && !unmatched.length ? 'Please correct the highlighted fields.' : message);
        },
      });
  }
}
