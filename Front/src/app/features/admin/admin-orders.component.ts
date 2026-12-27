import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap, tap } from 'rxjs';
import { AdminService } from '../../core/services/admin.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { StatusChipComponent } from '../../shared/components/status-chip.component';
import { OrderStatus, OrderSummary, PagedResult } from '../../shared/models/api.models';
import { ALL_ORDER_STATUSES, ORDER_STATUS_LABELS } from '../../shared/models/order-status';
import { apiErrorMessage } from '../../shared/utils/api-error';

export const ADMIN_ORDERS_PAGE_SIZE = 10;

@Component({
  selector: 'app-admin-orders',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatPaginatorModule,
    MatSelectModule,
    MatTableModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  template: `
    <app-page-header title="Orders" subtitle="Review, search and update customer orders" />

    <section class="filters surface">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Search by order number</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput type="search" [formControl]="searchControl" placeholder="HMB-20260101-ABC123" />
        @if (searchControl.value) {
          <button mat-icon-button matSuffix type="button" aria-label="Clear search" (click)="searchControl.setValue('')">
            <mat-icon>close</mat-icon>
          </button>
        }
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Status</mat-label>
        <mat-select [value]="status()" (selectionChange)="update({ status: $event.value || null, page: null })">
          <mat-option value="">All statuses</mat-option>
          @for (s of statuses; track s) {
            <mat-option [value]="s">{{ labels[s] }}</mat-option>
          }
        </mat-select>
      </mat-form-field>
    </section>

    @if (loading()) {
      <app-loading label="Loading orders…" />
    } @else if (error()) {
      <app-error-state [message]="error()!" (retry)="reload$.next()" />
    } @else if (items().length === 0) {
      <app-empty-state icon="receipt_long" title="No orders found" message="Try a different search or status filter." />
    } @else {
      <div class="surface table-wrap">
        <table mat-table [dataSource]="items()" aria-label="Orders">
          <ng-container matColumnDef="orderNumber">
            <th mat-header-cell *matHeaderCellDef>Order</th>
            <td mat-cell *matCellDef="let o"><a [routerLink]="['/admin/orders', o.id]">{{ o.orderNumber }}</a></td>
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
          <ng-container matColumnDef="actions">
            <th mat-header-cell *matHeaderCellDef><span class="visually-hidden">Actions</span></th>
            <td mat-cell *matCellDef="let o"><a mat-stroked-button [routerLink]="['/admin/orders', o.id]">Open</a></td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns"></tr>
        </table>
        <mat-paginator
          [length]="total()"
          [pageSize]="pageSize"
          [pageIndex]="page() - 1"
          [hidePageSize]="true"
          [showFirstLastButtons]="true"
          (page)="onPage($event)"
          aria-label="Select page of orders"
        />
      </div>
    }
  `,
  styles: `
    .filters {
      display: grid;
      grid-template-columns: 2fr 1fr;
      gap: 1rem;
      margin-bottom: 1rem;
      @media (max-width: 640px) {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class AdminOrdersComponent {
  private readonly admin = inject(AdminService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly pageSize = ADMIN_ORDERS_PAGE_SIZE;
  protected readonly columns = ['orderNumber', 'customerName', 'orderDate', 'itemCount', 'totalAmount', 'orderStatus', 'actions'];
  protected readonly statuses = ALL_ORDER_STATUSES;
  protected readonly labels = ORDER_STATUS_LABELS;
  protected readonly reload$ = new Subject<void>();

  private readonly params = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });
  protected readonly status = computed<OrderStatus | ''>(() => {
    const value = this.params().get('status');
    return ALL_ORDER_STATUSES.includes(value as OrderStatus) ? (value as OrderStatus) : '';
  });
  protected readonly search = computed(() => this.params().get('q') ?? '');
  protected readonly page = computed(() => Math.max(1, Number(this.params().get('page')) || 1));
  protected readonly searchControl = new FormControl('', { nonNullable: true });

  protected readonly items = signal<OrderSummary[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    effect(() => this.searchControl.setValue(this.search(), { emitEvent: false }));

    this.searchControl.valueChanges
      .pipe(debounceTime(300), map((v) => v.trim()), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe((q) => {
        if (q !== this.search()) this.update({ q: q || null, page: null });
      });

    const query$ = toObservable(computed(() => ({ status: this.status(), search: this.search(), page: this.page() })));
    this.reload$
      .pipe(
        startWith(undefined),
        switchMap(() => query$),
        tap(() => {
          this.loading.set(true);
          this.error.set(null);
        }),
        switchMap((query) =>
          this.admin.orders({ ...query, pageSize: this.pageSize }).pipe(
            catchError((e: unknown) => {
              this.error.set(apiErrorMessage(e, 'We could not load the orders.'));
              return of<PagedResult<OrderSummary>>({ items: [], page: 1, pageSize: this.pageSize, totalCount: 0, totalPages: 0 });
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        this.items.set(result.items);
        this.total.set(result.totalCount);
        this.loading.set(false);
      });
  }

  protected update(changes: Record<string, string | number | null>): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: changes, queryParamsHandling: 'merge', replaceUrl: true });
  }

  protected onPage(event: PageEvent): void {
    this.update({ page: event.pageIndex === 0 ? null : event.pageIndex + 1 });
  }
}
