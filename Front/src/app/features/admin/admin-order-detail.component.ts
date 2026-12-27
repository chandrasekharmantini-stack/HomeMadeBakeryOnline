import { Component, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { EMPTY, filter, switchMap } from 'rxjs';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { OrderViewComponent } from '../../shared/components/order-view.component';
import { Order, OrderStatus } from '../../shared/models/api.models';
import { ORDER_STATUS_ICONS, ORDER_STATUS_LABELS } from '../../shared/models/order-status';
import { apiErrorMessage } from '../../shared/utils/api-error';

@Component({
  selector: 'app-admin-order-detail',
  imports: [
    RouterLink,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    OrderViewComponent,
  ],
  template: `
    <a routerLink="/admin/orders" class="back"><mat-icon>arrow_back</mat-icon>Back to orders</a>

    @if (loading()) {
      <app-loading label="Loading order…" />
    } @else if (notFound()) {
      <app-empty-state icon="receipt_long" title="Order not found">
        <a mat-flat-button routerLink="/admin/orders">Back to orders</a>
      </app-empty-state>
    } @else if (error()) {
      <app-error-state [message]="error()!" (retry)="load()" />
    } @else if (order(); as o) {
      <section class="surface status-panel" aria-labelledby="upd-h">
        <h3 id="upd-h">Update order status</h3>
        @if (o.allowedNextStatuses.length === 0) {
          <p class="muted">This order is {{ labels[o.orderStatus] }} and can no longer be changed.</p>
        } @else {
          <div class="row">
            @for (s of o.allowedNextStatuses; track s) {
              <button
                mat-flat-button
                type="button"
                [class.danger]="s === 'Cancelled'"
                [disabled]="updating()"
                (click)="change(o, s)"
              >
                <mat-icon>{{ icons[s] }}</mat-icon>{{ s === 'Cancelled' ? 'Cancel order' : 'Mark as ' + labels[s] }}
              </button>
            }
            @if (updating()) {
              <mat-spinner [diameter]="22" />
            }
          </div>
        }
      </section>
      <app-order-view [order]="o" [showCustomer]="true" />
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .back {
      display: inline-flex;
      align-items: center;
      gap: 0.25rem;
      margin-bottom: 1rem;
    }
    .status-panel {
      margin-bottom: 1rem;
    }
    h3 {
      margin-bottom: 0.75rem;
    }
    .danger {
      --mdc-filled-button-container-color: var(--bk-danger);
      --mat-button-filled-container-color: var(--bk-danger);
    }
  `,
})
export class AdminOrderDetailComponent {
  private readonly admin = inject(AdminService);
  private readonly notifier = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly destroyRef = inject(DestroyRef);

  readonly id = input.required<string>();

  protected readonly labels = ORDER_STATUS_LABELS;
  protected readonly icons = ORDER_STATUS_ICONS;
  protected readonly order = signal<Order | null>(null);
  protected readonly loading = signal(true);
  protected readonly updating = signal(false);
  protected readonly notFound = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      this.id();
      this.load();
    });
  }

  protected load(): void {
    const id = Number(this.id());
    this.error.set(null);
    this.notFound.set(false);
    if (!Number.isInteger(id) || id <= 0) {
      this.loading.set(false);
      this.notFound.set(true);
      return;
    }
    this.loading.set(true);
    this.admin
      .order(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (o) => {
          this.order.set(o);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          if ((e as { status?: number }).status === 404) this.notFound.set(true);
          else this.error.set(apiErrorMessage(e, 'We could not load this order.'));
        },
      });
  }

  protected change(order: Order, status: OrderStatus): void {
    const confirmed$ =
      status === 'Cancelled'
        ? this.confirm.confirm({
            title: 'Cancel this order?',
            message: `Order ${order.orderNumber} will be cancelled and its stock returned. This cannot be undone.`,
            confirmLabel: 'Cancel order',
            destructive: true,
          })
        : this.confirm.confirm({
            title: 'Update status?',
            message: `Mark order ${order.orderNumber} as ${ORDER_STATUS_LABELS[status]}?`,
            confirmLabel: 'Update',
          });

    confirmed$
      .pipe(
        filter(Boolean),
        switchMap(() => {
          this.updating.set(true);
          return this.admin.updateOrderStatus(order.id, status);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (updated) => {
          this.updating.set(false);
          this.order.set(updated);
          this.notifier.success(`Order is now ${ORDER_STATUS_LABELS[updated.orderStatus]}.`);
        },
        error: (e: unknown) => {
          this.updating.set(false);
          this.notifier.error(apiErrorMessage(e, 'Could not update the order status.'));
          this.load();
        },
      });
  }
}
