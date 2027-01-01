import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { BAKERY } from '../../core/bakery.config';
import { ContactService } from '../../core/services/contact.service';
import { NotificationService } from '../../core/services/notification.service';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage, noWhitespaceOnly } from '../../shared/utils/form-utils';

@Component({
  selector: 'app-contact',
  imports: [
    RouterLink,
    ReactiveFormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
  ],
  template: `
    <div class="container page contact">
      <h1>Contact Us</h1>
      <p class="muted">Questions about an order, custom cakes or bulk requests? We'd love to hear from you.</p>
      <div class="cards">
        <div class="surface">
          <mat-icon>call</mat-icon>
          <h3>Call or WhatsApp</h3>
          <a [href]="'tel:' + phoneDigits">{{ bakery.phone }}</a>
        </div>
        <div class="surface">
          <mat-icon>mail</mat-icon>
          <h3>Email</h3>
          <a [href]="'mailto:' + bakery.email">{{ bakery.email }}</a>
        </div>
        <div class="surface">
          <mat-icon>schedule</mat-icon>
          <h3>Opening hours</h3>
          <p>{{ bakery.hours }}</p>
        </div>
        <div class="surface">
          <mat-icon>location_on</mat-icon>
          <h3>Kitchen</h3>
          <p>{{ bakery.address }}</p>
        </div>
      </div>

      <section class="surface enquiry">
        <h2>Send us a message</h2>
        @if (sent()) {
          <div class="alert alert-success" role="status">Thank you. Your enquiry has been sent to our bakery team.</div>
        }
        @if (formError()) {
          <div class="alert alert-error" role="alert">{{ formError() }}</div>
        }
        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label>Your name</mat-label>
            <input matInput formControlName="fullName" autocomplete="name" maxlength="100" />
            @if (form.controls.fullName.invalid && form.controls.fullName.touched) {
              <mat-error>{{ err(form.controls.fullName, 'Name') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Email</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="email" maxlength="256" />
            @if (form.controls.email.invalid && form.controls.email.touched) {
              <mat-error>{{ err(form.controls.email, 'Email') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Phone (optional)</mat-label>
            <input matInput type="tel" formControlName="phone" autocomplete="tel" maxlength="30" />
            @if (form.controls.phone.invalid && form.controls.phone.touched) {
              <mat-error>{{ err(form.controls.phone, 'Phone') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>How can we help?</mat-label>
            <textarea matInput formControlName="message" rows="5" maxlength="3000"></textarea>
            @if (form.controls.message.invalid && form.controls.message.touched) {
              <mat-error>{{ err(form.controls.message, 'Message') }}</mat-error>
            }
          </mat-form-field>

          <button mat-flat-button type="submit" [disabled]="loading()">
            @if (loading()) {
              <mat-spinner [diameter]="20" />
            } @else {
              Send enquiry
            }
          </button>
        </form>
      </section>
      <a mat-flat-button routerLink="/shop">Start shopping</a>
    </div>
  `,
  styles: `
    .contact {
      max-width: 900px;
    }
    .cards {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(250px, 1fr));
      gap: 1rem;
      margin: 1.5rem 0;
      mat-icon {
        color: var(--bk-caramel);
        font-size: 32px;
        width: 32px;
        height: 32px;
      }
      p {
        margin: 0;
      }
    }
    .enquiry {
      margin: 1.5rem 0;
      padding: 1.25rem;
      form {
        display: grid;
        gap: 0.5rem;
      }
    }
  `,
})
export class ContactComponent {
  private readonly fb = inject(FormBuilder);
  private readonly contact = inject(ContactService);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly bakery = BAKERY;
  protected readonly phoneDigits = BAKERY.phone.replace(/[^\d+]/g, '');
  protected readonly loading = signal(false);
  protected readonly sent = signal(false);
  protected readonly formError = signal('');
  protected readonly err = errorMessage;

  protected readonly form = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, noWhitespaceOnly, Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    phone: ['', Validators.maxLength(30)],
    message: ['', [Validators.required, noWhitespaceOnly, Validators.minLength(10), Validators.maxLength(3000)]],
  });

  protected submit(): void {
    this.formError.set('');
    this.sent.set(false);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const request = this.form.getRawValue();
    this.loading.set(true);
    this.contact
      .submit({
        fullName: request.fullName.trim(),
        email: request.email.trim(),
        phone: request.phone.trim() || null,
        message: request.message.trim(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.loading.set(false);
          this.sent.set(true);
          this.form.reset();
          this.notifier.success(response.message);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(error));
          const message = unmatched.length
            ? unmatched.join(' ')
            : apiErrorMessage(error, 'We could not send your enquiry. Please try again.');
          this.formError.set(message);
          this.notifier.error(message);
        },
      });
  }
}
