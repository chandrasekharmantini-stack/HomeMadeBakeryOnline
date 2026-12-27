import { CurrencyPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { Subject, catchError, combineLatest, debounceTime, distinctUntilChanged, filter, map, of, startWith, switchMap, tap } from 'rxjs';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProductService } from '../../core/services/product.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { PagedResult, ProductListItem } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { StockDialogComponent, StockDialogData } from './stock-dialog.component';

export const ADMIN_PRODUCTS_PAGE_SIZE = 10;

@Component({
  selector: 'app-admin-products',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    CurrencyPipe,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatMenuModule,
    MatPaginatorModule,
    MatSelectModule,
    MatTableModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    ImageUrlPipe,
  ],
  template: `
    <app-page-header title="Products" subtitle="Manage your catalogue, stock and availability">
      <a mat-flat-button routerLink="/admin/products/new"><mat-icon>add</mat-icon>Add product</a>
    </app-page-header>

    <section class="filters surface">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Search products</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput type="search" [formControl]="search" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Category</mat-label>
        <mat-select [formControl]="category">
          <mat-option [value]="null">All categories</mat-option>
          @for (c of categories(); track c.id) {
            <mat-option [value]="c.id">{{ c.name }}</mat-option>
          }
        </mat-select>
      </mat-form-field>
    </section>

    @if (loading()) {
      <app-loading label="Loading products…" />
    } @else if (error()) {
      <app-error-state [message]="error()!" (retry)="reload$.next()" />
    } @else if (items().length === 0) {
      <app-empty-state icon="inventory_2" title="No products found" message="Add a product or adjust your filters.">
        <a mat-flat-button routerLink="/admin/products/new">Add product</a>
      </app-empty-state>
    } @else {
      <div class="surface table-wrap">
        <table mat-table [dataSource]="items()" aria-label="Products">
          <ng-container matColumnDef="image">
            <th mat-header-cell *matHeaderCellDef><span class="visually-hidden">Image</span></th>
            <td mat-cell *matCellDef="let p"><img class="thumb" [src]="p.primaryImageUrl | imageUrl" alt="" /></td>
          </ng-container>
          <ng-container matColumnDef="name">
            <th mat-header-cell *matHeaderCellDef>Product</th>
            <td mat-cell *matCellDef="let p">
              <a [routerLink]="['/admin/products', p.id]" class="name">{{ p.name }}</a>
              <div class="muted small">{{ p.categoryName }}</div>
            </td>
          </ng-container>
          <ng-container matColumnDef="price">
            <th mat-header-cell *matHeaderCellDef>Price</th>
            <td mat-cell *matCellDef="let p">{{ p.price | currency: 'INR' : 'symbol' : '1.2-2' }} <span class="muted small">/ {{ p.unit }}</span></td>
          </ng-container>
          <ng-container matColumnDef="stock">
            <th mat-header-cell *matHeaderCellDef>Stock</th>
            <td mat-cell *matCellDef="let p">{{ p.availableQuantity }}</td>
          </ng-container>
          <ng-container matColumnDef="status">
            <th mat-header-cell *matHeaderCellDef>Status</th>
            <td mat-cell *matCellDef="let p">
              @if (!p.isAvailable) {
                <span class="tag off">Inactive</span>
              } @else if (!p.inStock) {
                <span class="tag out">Out of stock</span>
              } @else {
                <span class="tag on">Available</span>
              }
            </td>
          </ng-container>
          <ng-container matColumnDef="actions">
            <th mat-header-cell *matHeaderCellDef><span class="visually-hidden">Actions</span></th>
            <td mat-cell *matCellDef="let p" class="actions">
              <button mat-icon-button type="button" [matMenuTriggerFor]="menu" [attr.aria-label]="'Actions for ' + p.name">
                <mat-icon>more_vert</mat-icon>
              </button>
              <mat-menu #menu="matMenu">
                <a mat-menu-item [routerLink]="['/admin/products', p.id]"><mat-icon>visibility</mat-icon>View</a>
                <a mat-menu-item [routerLink]="['/admin/products', p.id, 'edit']"><mat-icon>edit</mat-icon>Edit</a>
                <button mat-menu-item type="button" (click)="updateStock(p)"><mat-icon>inventory</mat-icon>Update stock</button>
                <button mat-menu-item type="button" (click)="toggleAvailability(p)">
                  <mat-icon>{{ p.isAvailable ? 'visibility_off' : 'visibility' }}</mat-icon>
                  {{ p.isAvailable ? 'Deactivate' : 'Activate' }}
                </button>
                <button mat-menu-item type="button" (click)="remove(p)"><mat-icon>delete_outline</mat-icon>Delete</button>
              </mat-menu>
            </td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns" [class.inactive]="!row.isAvailable"></tr>
        </table>
        <mat-paginator
          [length]="total()"
          [pageSize]="pageSize"
          [pageIndex]="page() - 1"
          [hidePageSize]="true"
          [showFirstLastButtons]="true"
          (page)="onPage($event)"
          aria-label="Select page of products"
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
    .thumb {
      width: 52px;
      height: 52px;
      object-fit: cover;
      border-radius: 10px;
      display: block;
    }
    .name {
      font-weight: 600;
    }
    .small {
      font-size: 0.8rem;
    }
    .tag {
      padding: 0.15rem 0.65rem;
      border-radius: 999px;
      font-size: 0.75rem;
      font-weight: 600;
      &.on {
        background: #dcf3dd;
        color: #1b5e20;
      }
      &.out {
        background: #fff1cf;
        color: #8a5a00;
      }
      &.off {
        background: #eee;
        color: #555;
      }
    }
    tr.inactive td {
      opacity: 0.7;
    }
    .actions {
      text-align: right;
      width: 56px;
    }
    td img {
      margin: 6px 0;
    }
  `,
})
export class AdminProductsComponent {
  private readonly admin = inject(AdminService);
  private readonly products = inject(ProductService);
  private readonly dialog = inject(MatDialog);
  private readonly confirm = inject(ConfirmService);
  private readonly notifier = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly pageSize = ADMIN_PRODUCTS_PAGE_SIZE;
  protected readonly columns = ['image', 'name', 'price', 'stock', 'status', 'actions'];
  protected readonly reload$ = new Subject<void>();
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly category = new FormControl<number | null>(null);
  protected readonly categories = toSignal(this.products.categories().pipe(catchError(() => of([]))), { initialValue: [] });

  protected readonly items = signal<ProductListItem[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    const filters$ = combineLatest([
      this.search.valueChanges.pipe(debounceTime(300), map((v) => v.trim()), startWith(''), distinctUntilChanged()),
      this.category.valueChanges.pipe(startWith(null)),
    ]);

    filters$.pipe(takeUntilDestroyed()).subscribe(() => this.page.set(1));

    combineLatest([filters$, toObservable(this.page), this.reload$.pipe(startWith(undefined))])
      .pipe(
        tap(() => {
          this.loading.set(true);
          this.error.set(null);
        }),
        switchMap(([[search, category], page]) =>
          this.admin.products(search, category, page, this.pageSize).pipe(
            catchError((e: unknown) => {
              this.error.set(apiErrorMessage(e, 'We could not load the products.'));
              return of<PagedResult<ProductListItem>>({ items: [], page: 1, pageSize: this.pageSize, totalCount: 0, totalPages: 0 });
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

  protected onPage(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
  }

  protected updateStock(p: ProductListItem): void {
    const data: StockDialogData = { productId: p.id, name: p.name, unit: p.unit, availableQuantity: p.availableQuantity };
    this.dialog
      .open(StockDialogComponent, { data })
      .afterClosed()
      .pipe(filter(Boolean), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.reload$.next());
  }

  protected toggleAvailability(p: ProductListItem): void {
    const activate = !p.isAvailable;
    this.admin
      .updateStock(p.id, { isAvailable: activate })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.notifier.success(`${p.name} is now ${activate ? 'active' : 'inactive'}.`);
          this.reload$.next();
        },
        error: (e: unknown) => this.notifier.error(apiErrorMessage(e, 'Could not change availability.')),
      });
  }

  protected remove(p: ProductListItem): void {
    this.confirm
      .confirm({
        title: 'Delete this product?',
        message: `${p.name} will be removed from the shop. Existing orders keep their details. To hide it temporarily, use Deactivate instead.`,
        confirmLabel: 'Delete',
        destructive: true,
      })
      .pipe(
        filter(Boolean),
        switchMap(() => this.admin.deleteProduct(p.id)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.notifier.success(`${p.name} deleted.`);
          this.reload$.next();
        },
        error: (e: unknown) => this.notifier.error(apiErrorMessage(e, 'Could not delete the product.')),
      });
  }
}
