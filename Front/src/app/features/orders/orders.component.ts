import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { OrderService } from '../../core/services/order.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { StatusChipComponent } from '../../shared/components/status-chip.component';
import { Order, OrderSummary } from '../../shared/models/api.models';
import { apiErrorMessage } from '../../shared/utils/api-error';

export const ORDERS_PAGE_SIZE = 10;

@Component({
  selector: 'app-orders',
  imports: [
    RouterLink,
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatIconModule,
    MatPaginatorModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  template: `
    <div class="container page">
      <app-page-header title="My Orders" subtitle="Track your past and current orders" />

      @if (loading()) {
        <app-loading label="Loading your orders…" />
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (orders().length === 0) {
        <app-empty-state icon="receipt_long" title="No orders yet" message="When you place an order it will show up here.">
          <a mat-flat-button routerLink="/shop">Start shopping</a>
        </app-empty-state>
      } @else {
        <ul class="list">
          @for (o of orders(); track o.id) {
            <li class="surface order">
              <div class="top">
                <div>
                  <a class="num" [routerLink]="['/orders', o.id]">{{ o.orderNumber }}</a>
                  <div class="muted date">{{ o.orderDate | date: 'medium' }}</div>
                </div>
                <app-status-chip [status]="o.orderStatus" />
              </div>
              <div class="products">
                @if (details()[o.id]; as d) {
                  @for (item of d.items; track $index) {
                    <span class="pill">{{ item.productName }} × {{ item.quantity }}</span>
                  }
                } @else {
                  <span class="muted">{{ o.itemCount }} item{{ o.itemCount === 1 ? '' : 's' }}</span>
                }
              </div>
              <div class="bottom">
                <span class="price">{{ o.totalAmount | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
                <a mat-stroked-button [routerLink]="['/orders', o.id]">View details</a>
              </div>
            </li>
          }
        </ul>
        <mat-paginator
          [length]="total()"
          [pageSize]="pageSize"
          [pageIndex]="page() - 1"
          [hidePageSize]="true"
          [showFirstLastButtons]="true"
          (page)="onPage($event)"
          aria-label="Select page of orders"
        />
      }
    </div>
  `,
  styles: `
    .list {
      list-style: none;
      margin: 0;
      padding: 0;
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .order {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }
    .top,
    .bottom {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      flex-wrap: wrap;
    }
    .num {
      font-weight: 600;
      font-size: 1.05rem;
    }
    .date {
      font-size: 0.85rem;
    }
    .products {
      display: flex;
      flex-wrap: wrap;
      gap: 0.4rem;
    }
    .pill {
      background: var(--bk-cream-deep);
      border-radius: 999px;
      padding: 0.15rem 0.75rem;
      font-size: 0.85rem;
    }
    .price {
      font-size: 1.15rem;
    }
    mat-paginator {
      margin-top: 1rem;
      background: transparent;
    }
  `,
})
export class OrdersComponent implements OnInit {
  private readonly service = inject(OrderService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly pageSize = ORDERS_PAGE_SIZE;
  protected readonly orders = signal<OrderSummary[]>([]);
  /** Product lines per order, loaded after the list because the summary endpoint only has an item count. */
  protected readonly details = signal<Record<number, Order>>({});
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.service
      .list(this.page(), this.pageSize)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.orders.set(result.items);
          this.total.set(result.totalCount);
          this.loading.set(false);
          this.loadDetails(result.items);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.error.set(apiErrorMessage(e, 'We could not load your orders.'));
        },
      });
  }

  protected onPage(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
    this.load();
  }

  private loadDetails(items: OrderSummary[]): void {
    this.details.set({});
    if (!items.length) return;
    forkJoin(items.map((o) => this.service.get(o.id).pipe(catchError(() => of(null)))))
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((all) => {
        const map: Record<number, Order> = {};
        all.forEach((order) => {
          if (order) map[order.id] = order;
        });
        this.details.set(map);
      });
  }
}
