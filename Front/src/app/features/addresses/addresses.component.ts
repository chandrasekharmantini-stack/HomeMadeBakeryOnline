import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { filter, switchMap } from 'rxjs';
import { AddressService } from '../../core/services/address.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { Address } from '../../shared/models/api.models';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { AddressDialogComponent, AddressDialogData } from './address-dialog.component';

export const MAX_ADDRESSES = 10;

@Component({
  selector: 'app-addresses',
  imports: [
    MatButtonModule,
    MatIconModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
  ],
  template: `
    <div class="container page">
      <app-page-header title="My Addresses" subtitle="Manage where we deliver your bakes">
        <button mat-flat-button type="button" [disabled]="atLimit()" (click)="openForm(null)">
          <mat-icon>add_location_alt</mat-icon>Add address
        </button>
      </app-page-header>

      @if (atLimit()) {
        <div class="alert alert-warn" role="status">
          <mat-icon>info</mat-icon>You can save up to {{ max }} addresses. Delete one to add another.
        </div>
      }

      @if (loading()) {
        <app-loading label="Loading addresses…" />
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (addresses().length === 0) {
        <app-empty-state icon="location_off" title="No saved addresses" message="Add a delivery address to speed up checkout.">
          <button mat-flat-button type="button" (click)="openForm(null)">Add your first address</button>
        </app-empty-state>
      } @else {
        <div class="grid">
          @for (a of addresses(); track a.id) {
            <article class="surface card" [class.default]="a.isDefault">
              <header>
                <span class="type"><mat-icon aria-hidden="true">{{ typeIcon(a.addressType) }}</mat-icon>{{ a.addressType }}</span>
                @if (a.isDefault) {
                  <span class="badge">Default</span>
                }
              </header>
              <address>
                {{ a.addressLine1 }}<br />
                @if (a.addressLine2) {
                  {{ a.addressLine2 }}<br />
                }
                {{ a.city }}, {{ a.state }} – {{ a.pincode }}
                @if (a.landmark) {
                  <br /><span class="muted">Landmark: {{ a.landmark }}</span>
                }
              </address>
              <footer>
                @if (!a.isDefault) {
                  <button mat-button type="button" [disabled]="busy()" (click)="makeDefault(a)">Set as default</button>
                }
                <span class="spacer"></span>
                <button mat-icon-button type="button" aria-label="Edit address" (click)="openForm(a)"><mat-icon>edit</mat-icon></button>
                <button mat-icon-button type="button" aria-label="Delete address" [disabled]="busy()" (click)="remove(a)">
                  <mat-icon>delete_outline</mat-icon>
                </button>
              </footer>
            </article>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
      gap: 1rem;
    }
    .card {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      &.default {
        border-color: var(--bk-caramel);
      }
      header {
        display: flex;
        justify-content: space-between;
        align-items: center;
      }
      address {
        font-style: normal;
        line-height: 1.5;
        flex: 1;
      }
      footer {
        display: flex;
        align-items: center;
        border-top: 1px solid var(--bk-border);
        padding-top: 0.5rem;
      }
    }
    .type {
      display: inline-flex;
      align-items: center;
      gap: 0.3rem;
      font-weight: 600;
      color: var(--bk-choc);
    }
    .badge {
      background: var(--bk-choc);
      color: #fffaf1;
      border-radius: 999px;
      padding: 0.1rem 0.7rem;
      font-size: 0.75rem;
    }
    .alert {
      margin-bottom: 1rem;
    }
  `,
})
export class AddressesComponent implements OnInit {
  private readonly service = inject(AddressService);
  private readonly dialog = inject(MatDialog);
  private readonly confirm = inject(ConfirmService);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly max = MAX_ADDRESSES;
  protected readonly addresses = signal<Address[]>([]);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly atLimit = computed(() => this.addresses().length >= MAX_ADDRESSES);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.service
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (list) => {
          this.addresses.set(list);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.error.set(apiErrorMessage(e, 'We could not load your addresses.'));
        },
      });
  }

  protected openForm(address: Address | null): void {
    const data: AddressDialogData = { address, isFirst: this.addresses().length === 0 };
    this.dialog
      .open<AddressDialogComponent, AddressDialogData, Address>(AddressDialogComponent, { data, maxWidth: '95vw' })
      .afterClosed()
      .pipe(filter(Boolean), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.load());
  }

  protected makeDefault(address: Address): void {
    this.busy.set(true);
    this.service
      .setDefault(address.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.notifier.success('Default address updated.');
          this.load();
        },
        error: (e: unknown) => {
          this.busy.set(false);
          this.notifier.error(apiErrorMessage(e, 'Could not set the default address.'));
        },
      });
  }

  protected remove(address: Address): void {
    this.confirm
      .confirm({
        title: 'Delete this address?',
        message: `${address.addressLine1}, ${address.city} will be removed. Past orders keep their delivery details.`,
        confirmLabel: 'Delete',
        destructive: true,
      })
      .pipe(
        filter(Boolean),
        switchMap(() => {
          this.busy.set(true);
          return this.service.delete(address.id);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.notifier.success('Address deleted.');
          this.load();
        },
        error: (e: unknown) => {
          this.busy.set(false);
          this.notifier.error(apiErrorMessage(e, 'Could not delete the address.'));
        },
      });
  }

  protected typeIcon(type: string): string {
    return type === 'Work' ? 'business' : type === 'Other' ? 'place' : 'home';
  }
}
