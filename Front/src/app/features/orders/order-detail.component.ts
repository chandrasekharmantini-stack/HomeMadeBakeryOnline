import { Component, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { OrderService } from '../../core/services/order.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { OrderViewComponent } from '../../shared/components/order-view.component';
import { Order } from '../../shared/models/api.models';
import { apiErrorMessage } from '../../shared/utils/api-error';

@Component({
  selector: 'app-order-detail',
  imports: [
    RouterLink,
    MatButtonModule,
    MatIconModule,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    OrderViewComponent,
  ],
  template: `
    <div class="container page">
      <a routerLink="/orders" class="back"><mat-icon>arrow_back</mat-icon>Back to my orders</a>

      @if (loading()) {
        <app-loading label="Loading order…" />
      } @else if (notFound()) {
        <app-empty-state icon="receipt_long" title="Order not found" message="We couldn't find that order on your account.">
          <a mat-flat-button routerLink="/orders">View my orders</a>
        </app-empty-state>
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (order(); as o) {
        @if (placed()) {
          <div class="alert alert-success banner" role="status">
            <mat-icon>celebration</mat-icon>
            <div>
              <strong>Thank you! Your order has been placed.</strong>
              <div>Your order number is <strong>{{ o.orderNumber }}</strong>. We'll start baking soon.</div>
            </div>
          </div>
        }
        <app-order-view [order]="o" />
      }
    </div>
  `,
  styles: `
    .back {
      display: inline-flex;
      align-items: center;
      gap: 0.25rem;
      margin-bottom: 1rem;
    }
    .banner {
      margin-bottom: 1rem;
      mat-icon {
        font-size: 32px;
        width: 32px;
        height: 32px;
      }
    }
  `,
})
export class OrderDetailComponent {
  private readonly service = inject(OrderService);
  private readonly destroyRef = inject(DestroyRef);

  /** Bound from the `:id` route parameter and the `?placed` query parameter. */
  readonly id = input.required<string>();
  readonly placed = input<string | undefined>(undefined);

  protected readonly order = signal<Order | null>(null);
  protected readonly loading = signal(true);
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
    this.service
      .get(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          this.order.set(order);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          if ((e as { status?: number }).status === 404) this.notFound.set(true);
          else this.error.set(apiErrorMessage(e, 'We could not load this order.'));
        },
      });
  }
}
