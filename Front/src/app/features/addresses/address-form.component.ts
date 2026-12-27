import { Component, DestroyRef, effect, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { AddressService } from '../../core/services/address.service';
import { NotificationService } from '../../core/services/notification.service';
import { Address, AddressType, SaveAddressRequest } from '../../shared/models/api.models';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage, pincodeValidator, requiredTrimmed } from '../../shared/utils/form-utils';

export const INDIAN_STATES = [
  'Andaman and Nicobar Islands',
  'Andhra Pradesh',
  'Arunachal Pradesh',
  'Assam',
  'Bihar',
  'Chandigarh',
  'Chhattisgarh',
  'Dadra and Nagar Haveli and Daman and Diu',
  'Delhi',
  'Goa',
  'Gujarat',
  'Haryana',
  'Himachal Pradesh',
  'Jammu and Kashmir',
  'Jharkhand',
  'Karnataka',
  'Kerala',
  'Ladakh',
  'Lakshadweep',
  'Madhya Pradesh',
  'Maharashtra',
  'Manipur',
  'Meghalaya',
  'Mizoram',
  'Nagaland',
  'Odisha',
  'Puducherry',
  'Punjab',
  'Rajasthan',
  'Sikkim',
  'Tamil Nadu',
  'Telangana',
  'Tripura',
  'Uttar Pradesh',
  'Uttarakhand',
  'West Bengal',
] as const;

export const ADDRESS_TYPES: AddressType[] = ['Home', 'Work', 'Other'];

/** Create/edit form that saves through AddressService. Used on the Addresses page and in checkout. */
@Component({
  selector: 'app-address-form',
  imports: [
    ReactiveFormsModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
  ],
  template: `
    @if (formError()) {
      <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
    }
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate class="form-grid">
      <mat-form-field appearance="outline" class="full">
        <mat-label>Address line 1</mat-label>
        <input matInput formControlName="addressLine1" autocomplete="address-line1" maxlength="200" />
        @if (form.controls.addressLine1.invalid) {
          <mat-error>{{ err(form.controls.addressLine1, 'Address line 1') }}</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline" class="full">
        <mat-label>Address line 2 (optional)</mat-label>
        <input matInput formControlName="addressLine2" autocomplete="address-line2" maxlength="200" />
        @if (form.controls.addressLine2.invalid) {
          <mat-error>{{ err(form.controls.addressLine2, 'Address line 2') }}</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline">
        <mat-label>City</mat-label>
        <input matInput formControlName="city" autocomplete="address-level2" maxlength="100" />
        @if (form.controls.city.invalid) {
          <mat-error>{{ err(form.controls.city, 'City') }}</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline">
        <mat-label>State</mat-label>
        <mat-select formControlName="state">
          @for (s of states; track s) {
            <mat-option [value]="s">{{ s }}</mat-option>
          }
        </mat-select>
        @if (form.controls.state.invalid) {
          <mat-error>{{ err(form.controls.state, 'State') }}</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline">
        <mat-label>Pincode</mat-label>
        <input matInput formControlName="pincode" inputmode="numeric" autocomplete="postal-code" maxlength="6" />
        @if (form.controls.pincode.invalid) {
          <mat-error>{{ err(form.controls.pincode, 'Pincode') }}</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline">
        <mat-label>Landmark (optional)</mat-label>
        <input matInput formControlName="landmark" maxlength="200" />
        @if (form.controls.landmark.invalid) {
          <mat-error>{{ err(form.controls.landmark, 'Landmark') }}</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline">
        <mat-label>Address type</mat-label>
        <mat-select formControlName="addressType">
          @for (t of types; track t) {
            <mat-option [value]="t">{{ t }}</mat-option>
          }
        </mat-select>
      </mat-form-field>

      <div class="default">
        <mat-checkbox formControlName="isDefault">Make this my default address</mat-checkbox>
      </div>

      <div class="full actions">
        @if (cancellable()) {
          <button mat-button type="button" (click)="cancelled.emit()">Cancel</button>
        }
        <button mat-flat-button type="submit" [disabled]="saving()">
          @if (saving()) {
            <mat-spinner [diameter]="20" />
          } @else {
            {{ address() ? 'Save changes' : 'Save address' }}
          }
        </button>
      </div>
    </form>
  `,
  styles: `
    .actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
    .default {
      display: flex;
      align-items: center;
      min-height: 56px;
    }
  `,
})
export class AddressFormComponent {
  private readonly fb = inject(FormBuilder);
  private readonly addresses = inject(AddressService);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly address = input<Address | null>(null);
  readonly cancellable = input(true);
  /** Preselects "default" for a customer's first address. */
  readonly defaultByDefault = input(false);
  readonly saved = output<Address>();
  readonly cancelled = output<void>();

  protected readonly err = errorMessage;
  protected readonly states = INDIAN_STATES;
  protected readonly types = ADDRESS_TYPES;
  protected readonly saving = signal(false);
  protected readonly formError = signal('');

  protected readonly form = this.fb.nonNullable.group({
    addressLine1: ['', [...requiredTrimmed, Validators.maxLength(200)]],
    addressLine2: ['', [Validators.maxLength(200)]],
    city: ['', [...requiredTrimmed, Validators.maxLength(100)]],
    state: ['', [Validators.required]],
    pincode: ['', [Validators.required, pincodeValidator()]],
    landmark: ['', [Validators.maxLength(200)]],
    addressType: this.fb.nonNullable.control<AddressType>('Home', Validators.required),
    isDefault: [false],
  });

  constructor() {
    effect(() => {
      const a = this.address();
      this.formError.set('');
      this.form.reset({
        addressLine1: a?.addressLine1 ?? '',
        addressLine2: a?.addressLine2 ?? '',
        city: a?.city ?? '',
        state: a?.state ?? '',
        pincode: a?.pincode ?? '',
        landmark: a?.landmark ?? '',
        addressType: a?.addressType ?? 'Home',
        isDefault: a?.isDefault ?? this.defaultByDefault(),
      });
    });
  }

  protected submit(): void {
    this.formError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const request: SaveAddressRequest = {
      addressLine1: v.addressLine1.trim(),
      addressLine2: v.addressLine2.trim() || null,
      city: v.city.trim(),
      state: v.state,
      pincode: v.pincode.trim(),
      landmark: v.landmark.trim() || null,
      addressType: v.addressType,
      isDefault: v.isDefault,
    };
    const existing = this.address();
    const call = existing ? this.addresses.update(existing.id, request) : this.addresses.create(request);

    this.saving.set(true);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.notifier.success(existing ? 'Address updated.' : 'Address saved.');
        this.saved.emit(saved);
      },
      error: (error: unknown) => {
        this.saving.set(false);
        const unmatched = applyServerErrors(this.form, asProblem(error));
        const message = unmatched.length ? unmatched.join(' ') : asProblem(error)?.errors ? '' : apiErrorMessage(error, 'Could not save the address.');
        this.formError.set(message);
        this.notifier.error(message || 'Please correct the highlighted fields.');
      },
    });
  }
}
