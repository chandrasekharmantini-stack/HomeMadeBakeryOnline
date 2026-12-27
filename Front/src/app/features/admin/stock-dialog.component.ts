import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { Product } from '../../shared/models/api.models';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage } from '../../shared/utils/form-utils';

export interface StockDialogData {
  productId: number;
  name: string;
  unit: string;
  availableQuantity: number;
}

@Component({
  selector: 'app-stock-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonToggleModule,
    MatProgressSpinnerModule,
  ],
  template: `
    <h2 mat-dialog-title>Update stock – {{ data.name }}</h2>
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <mat-dialog-content>
        <p class="muted">Currently <strong>{{ data.availableQuantity }}</strong> {{ data.unit }} available.</p>
        @if (formError()) {
          <div class="alert alert-error" role="alert">{{ formError() }}</div>
        }
        <mat-button-toggle-group formControlName="mode" aria-label="Stock update mode" class="modes">
          <mat-button-toggle value="set">Set quantity</mat-button-toggle>
          <mat-button-toggle value="adjust">Add / remove</mat-button-toggle>
        </mat-button-toggle-group>
        <mat-form-field appearance="outline">
          <mat-label>{{ form.controls.mode.value === 'set' ? 'New available quantity' : 'Adjust by (use − to remove)' }}</mat-label>
          <input matInput type="number" formControlName="amount" step="1" />
          @if (form.controls.amount.invalid) {
            <mat-error>{{ err(form.controls.amount, 'Quantity') }}</mat-error>
          }
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>Cancel</button>
        <button mat-flat-button type="submit" [disabled]="saving()">
          @if (saving()) {
            <mat-spinner [diameter]="20" />
          } @else {
            Update stock
          }
        </button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    .modes {
      margin-bottom: 1rem;
    }
    mat-dialog-content {
      min-width: min(380px, 75vw);
    }
  `,
})
export class StockDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly admin = inject(AdminService);
  private readonly notifier = inject(NotificationService);
  private readonly ref = inject<MatDialogRef<StockDialogComponent, Product>>(MatDialogRef);
  protected readonly data = inject<StockDialogData>(MAT_DIALOG_DATA);

  protected readonly err = errorMessage;
  protected readonly saving = signal(false);
  protected readonly formError = signal('');

  protected readonly form = this.fb.nonNullable.group({
    mode: ['set' as 'set' | 'adjust'],
    amount: [this.data.availableQuantity, [Validators.required, Validators.min(-100000), Validators.max(100000)]],
  });

  constructor() {
    this.form.controls.mode.valueChanges.subscribe((mode) => {
      this.form.controls.amount.setValue(mode === 'set' ? this.data.availableQuantity : 0);
      this.form.controls.amount.setValidators(
        mode === 'set'
          ? [Validators.required, Validators.min(0), Validators.max(100000)]
          : [Validators.required, Validators.min(-100000), Validators.max(100000)],
      );
    });
  }

  protected submit(): void {
    this.formError.set('');
    const { mode, amount } = this.form.getRawValue();
    if (this.form.invalid || !Number.isInteger(Number(amount))) {
      this.form.controls.amount.setErrors({ pattern: true });
      this.form.markAllAsTouched();
      return;
    }
    const value = Number(amount);
    this.saving.set(true);
    this.admin
      .updateStock(this.data.productId, mode === 'set' ? { availableQuantity: value } : { adjustBy: value })
      .subscribe({
        next: (product) => {
          this.saving.set(false);
          this.notifier.success('Stock updated.');
          this.ref.close(product);
        },
        error: (e: unknown) => {
          this.saving.set(false);
          const unmatched = applyServerErrors(this.form, asProblem(e));
          this.formError.set(unmatched.length ? unmatched.join(' ') : apiErrorMessage(e, 'Could not update the stock.'));
        },
      });
  }
}
