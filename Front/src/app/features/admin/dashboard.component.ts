import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { AdminService } from '../../core/services/admin.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { StatusChipComponent } from '../../shared/components/status-chip.component';
import { Dashboard } from '../../shared/models/api.models';
import { apiErrorMessage } from '../../shared/utils/api-error';

interface Stat {
  key: keyof Omit<Dashboard, 'recentOrders'>;
  label: string;
  icon: string;
  tone: string;
  link: string;
  query?: Record<string, string>;
}

@Component({
  selector: 'app-admin-dashboard',
  imports: [
    RouterLink,
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatIconModule,
    MatTableModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  template: `
    <app-page-header title="Dashboard" subtitle="Your bakery at a glance">
      <a mat-stroked-button routerLink="/admin/products/new"><mat-icon>add</mat-icon>New product</a>
      <a mat-flat-button routerLink="/admin/orders"><mat-icon>receipt_long</mat-icon>Manage orders</a>
    </app-page-header>

    @if (loading()) {
      <app-loading label="Loading dashboard…" />
    } @else if (error()) {
      <app-error-state [message]="error()!" (retry)="load()" />
    } @else if (data(); as d) {
      <section class="stats" aria-label="Key figures">
        @for (s of stats; track s.key) {
          <a class="stat surface tone-{{ s.tone }}" [routerLink]="s.link" [queryParams]="s.query">
            <mat-icon aria-hidden="true">{{ s.icon }}</mat-icon>
            <div>
              <div class="value">{{ d[s.key] }}</div>
              <div class="label">{{ s.label }}</div>
            </div>
          </a>
        }
      </section>

      <section class="surface recent" aria-labelledby="recent-h">
        <div class="row">
          <h3 id="recent-h">Recent orders</h3>
          <span class="spacer"></span>
          <a routerLink="/admin/orders">View all</a>
        </div>
        @if (d.recentOrders.length === 0) {
          <app-empty-state icon="receipt_long" title="No orders yet" message="New orders will appear here as customers place them." />
        } @else {
          <div class="table-wrap">
            <table mat-table [dataSource]="d.recentOrders">
              <ng-container matColumnDef="orderNumber">
                <th mat-header-cell *matHeaderCellDef>Order</th>
                <td mat-cell *matCellDef="let o">
                  <a [routerLink]="['/admin/orders', o.id]">{{ o.orderNumber }}</a>
                </td>
              </ng-container>
              <ng-container matColumnDef="customerName">
                <th mat-header-cell *matHeaderCellDef>Customer</th>
                <td mat-cell *matCellDef="let o">{{ o.customerName }}</td>
              </ng-container>
              <ng-container matColumnDef="orderDate">
                <th mat-header-cell *matHeaderCellDef>Date</th>
                <td mat-cell *matCellDef="let o">{{ o.orderDate | date: 'medium' }}</td>
              </ng-container>
              <ng-container matColumnDef="itemCount">
                <th mat-header-cell *matHeaderCellDef>Items</th>
                <td mat-cell *matCellDef="let o">{{ o.itemCount }}</td>
              </ng-container>
              <ng-container matColumnDef="totalAmount">
                <th mat-header-cell *matHeaderCellDef>Total</th>
                <td mat-cell *matCellDef="let o">{{ o.totalAmount | currency: 'INR' : 'symbol' : '1.2-2' }}</td>
              </ng-container>
              <ng-container matColumnDef="orderStatus">
                <th mat-header-cell *matHeaderCellDef>Status</th>
                <td mat-cell *matCellDef="let o"><app-status-chip [status]="o.orderStatus" /></td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="columns"></tr>
              <tr mat-row *matRowDef="let row; columns: columns"></tr>
            </table>
          </div>
        }
      </section>
    }
  `,
  styles: `
    .stats {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
      gap: 1rem;
      margin-bottom: 1.5rem;
    }
    .stat {
      display: flex;
      align-items: center;
      gap: 1rem;
      color: inherit;
      transition: transform 0.15s;
      &:hover {
        transform: translateY(-2px);
        text-decoration: none;
      }
      mat-icon {
        width: 52px;
        height: 52px;
        font-size: 28px;
        display: grid;
        place-items: center;
        border-radius: 14px;
        background: var(--bk-cream-deep);
        color: var(--bk-choc);
      }
      .value {
        font-family: 'Playfair Display', serif;
        font-size: 2rem;
        font-weight: 700;
        line-height: 1;
        color: var(--bk-choc);
      }
      .label {
        font-size: 0.85rem;
        color: #6e5546;
        margin-top: 0.25rem;
      }
      &.tone-good mat-icon {
        background: #dcf3dd;
        color: #1b5e20;
      }
      &.tone-bad mat-icon {
        background: #fbe0de;
        color: #8c1d18;
      }
      &.tone-warn mat-icon {
        background: #fff1cf;
        color: #8a5a00;
      }
      &.tone-info mat-icon {
        background: #dcecff;
        color: #14477a;
      }
    }
    .recent h3 {
      margin: 0;
    }
  `,
})
export class DashboardComponent implements OnInit {
  private readonly admin = inject(AdminService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly data = signal<Dashboard | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly columns = ['orderNumber', 'customerName', 'orderDate', 'itemCount', 'totalAmount', 'orderStatus'];

  protected readonly stats: Stat[] = [
    { key: 'totalProducts', label: 'Total products', icon: 'inventory_2', tone: 'neutral', link: '/admin/products' },
    { key: 'availableProducts', label: 'Available products', icon: 'check_circle', tone: 'good', link: '/admin/products' },
    { key: 'outOfStockProducts', label: 'Out-of-stock products', icon: 'production_quantity_limits', tone: 'bad', link: '/admin/products' },
    { key: 'totalOrders', label: 'Total orders', icon: 'receipt_long', tone: 'neutral', link: '/admin/orders' },
    { key: 'pendingOrders', label: 'Pending orders', icon: 'hourglass_top', tone: 'warn', link: '/admin/orders', query: { status: 'Pending' } },
    { key: 'confirmedOrders', label: 'Confirmed orders', icon: 'thumb_up', tone: 'info', link: '/admin/orders', query: { status: 'Confirmed' } },
    { key: 'deliveredOrders', label: 'Delivered orders', icon: 'verified', tone: 'good', link: '/admin/orders', query: { status: 'Delivered' } },
  ];

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.admin
      .dashboard()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (d) => {
          this.data.set(d);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.error.set(apiErrorMessage(e, 'We could not load the dashboard.'));
        },
      });
  }
}
