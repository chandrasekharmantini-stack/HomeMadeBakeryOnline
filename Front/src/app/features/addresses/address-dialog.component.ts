import { Component, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Address } from '../../shared/models/api.models';
import { AddressFormComponent } from './address-form.component';

export interface AddressDialogData {
  address: Address | null;
  isFirst: boolean;
}

@Component({
  selector: 'app-address-dialog',
  imports: [MatDialogModule, AddressFormComponent],
  template: `
    <h2 mat-dialog-title>{{ data.address ? 'Edit address' : 'Add a new address' }}</h2>
    <mat-dialog-content>
      <app-address-form
        [address]="data.address"
        [defaultByDefault]="data.isFirst"
        (saved)="ref.close($event)"
        (cancelled)="ref.close()"
      />
    </mat-dialog-content>
  `,
  styles: `
    mat-dialog-content {
      min-width: min(560px, 80vw);
      padding-top: 0.5rem;
    }
  `,
})
export class AddressDialogComponent {
  protected readonly data = inject<AddressDialogData>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<AddressDialogComponent, Address>>(MatDialogRef);
}
