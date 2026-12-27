import { Component, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Router } from '@angular/router';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap, tap } from 'rxjs';
import { ProductService } from '../../core/services/product.service';
import { QuickAddService } from '../../core/services/quick-add.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { ProductCardComponent } from '../../shared/components/product-card.component';
import { ProductListItem } from '../../shared/models/api.models';
import { apiErrorMessage } from '../../shared/utils/api-error';

export type PriceSort = 'default' | 'price-asc' | 'price-desc';
export const SHOP_PAGE_SIZE = 12;

@Component({
  selector: 'app-shop',
  imports: [
    ReactiveFormsModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatIconModule,
    MatButtonModule,
    MatPaginatorModule,
    PageHeaderComponent,
    ProductCardComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
  ],
  template: `
    <div class="container page">
      <app-page-header title="Our Bakes" subtitle="Freshly baked homemade biscuits and cakes" />

      <section class="filters surface" aria-label="Product filters">
        <mat-form-field appearance="outline" subscriptSizing="dynamic" class="search">
          <mat-label>Search products</mat-label>
          <mat-icon matPrefix>search</mat-icon>
          <input matInput type="search" [formControl]="searchControl" placeholder="e.g. butter biscuits" />
          @if (searchControl.value) {
            <button mat-icon-button matSuffix type="button" aria-label="Clear search" (click)="searchControl.setValue('')">
              <mat-icon>close</mat-icon>
            </button>
          }
        </mat-form-field>

        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>Category</mat-label>
          <mat-select [value]="categoryId()" (selectionChange)="update({ category: $event.value, page: null })">
            <mat-option [value]="null">All categories</mat-option>
            @for (c of categories(); track c.id) {
              <mat-option [value]="c.id">{{ c.name }}</mat-option>
            }
          </mat-select>
        </mat-form-field>

        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>Sort by price</mat-label>
          <mat-select [value]="sort()" (selectionChange)="update({ sort: $event.value === 'default' ? null : $event.value, page: null })">
            <mat-option value="default">Featured</mat-option>
            <mat-option value="price-asc">Price: low to high</mat-option>
            <mat-option value="price-desc">Price: high to low</mat-option>
          </mat-select>
        </mat-form-field>
      </section>

      @if (loading()) {
        <app-loading label="Loading products…" />
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="reload$.next()" />
      } @else if (sorted().length === 0) {
        <app-empty-state
          icon="search_off"
          title="No products found"
          [message]="hasFilters() ? 'Try a different search or category.' : 'New bakes are on their way. Please check back soon.'"
        >
          @if (hasFilters()) {
            <button mat-flat-button type="button" (click)="clearFilters()">Clear filters</button>
          }
        </app-empty-state>
      } @else {
        <p class="muted count" aria-live="polite">{{ sorted().length }} product{{ sorted().length === 1 ? '' : 's' }}</p>
        <div class="grid-products">
          @for (p of pageItems(); track p.id) {
            <app-product-card [product]="p" [adding]="quickAdd.addingProductId() === p.id" (addToCart)="quickAdd.add($event)" />
          }
        </div>
        <mat-paginator
          [length]="sorted().length"
          [pageSize]="pageSize"
          [pageIndex]="pageIndex()"
          [hidePageSize]="true"
          [showFirstLastButtons]="true"
          (page)="onPage($event)"
          aria-label="Select page of products"
        />
      }
    </div>
  `,
  styles: `
    .filters {
      display: grid;
      grid-template-columns: 2fr 1fr 1fr;
      gap: 1rem;
      margin-bottom: 1.5rem;
      @media (max-width: 760px) {
        grid-template-columns: 1fr;
      }
    }
    .count {
      margin: 0 0 0.75rem;
      font-size: 0.9rem;
    }
    mat-paginator {
      margin-top: 1.5rem;
      background: transparent;
    }
  `,
})
export class ShopComponent {
  private readonly products = inject(ProductService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly quickAdd = inject(QuickAddService);

  protected readonly pageSize = SHOP_PAGE_SIZE;
  protected readonly reload$ = new Subject<void>();

  private readonly params = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });
  protected readonly categoryId = computed(() => Number(this.params().get('category')) || null);
  protected readonly search = computed(() => this.params().get('q') ?? '');
  protected readonly sort = computed<PriceSort>(() => {
    const value = this.params().get('sort');
    return value === 'price-asc' || value === 'price-desc' ? value : 'default';
  });
  protected readonly pageIndex = computed(() => Math.max(0, (Number(this.params().get('page')) || 1) - 1));

  protected readonly categories = toSignal(this.products.categories().pipe(catchError(() => of([]))), { initialValue: [] });
  protected readonly searchControl = new FormControl('', { nonNullable: true });

  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  private readonly items = signal<ProductListItem[]>([]);

  protected readonly hasFilters = computed(() => !!this.search() || this.categoryId() !== null);

  protected readonly sorted = computed(() => {
    const list = [...this.items()];
    if (this.sort() === 'price-asc') list.sort((a, b) => a.price - b.price);
    if (this.sort() === 'price-desc') list.sort((a, b) => b.price - a.price);
    return list;
  });

  protected readonly pageItems = computed(() => {
    const start = this.pageIndex() * this.pageSize;
    return this.sorted().slice(start, start + this.pageSize);
  });

  constructor() {
    effect(() => this.searchControl.setValue(this.search(), { emitEvent: false }));

    this.searchControl.valueChanges
      .pipe(debounceTime(300), map((v) => v.trim()), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe((q) => {
        if (q !== this.search()) this.update({ q: q || null, page: null });
      });

    const filters$ = toObservable(computed(() => ({ categoryId: this.categoryId(), search: this.search() })));
    this.reload$
      .pipe(
        startWith(undefined),
        switchMap(() => filters$),
        tap(() => {
          this.loading.set(true);
          this.error.set(null);
        }),
        switchMap((filters) =>
          this.products.listAll(filters).pipe(
            catchError((e: unknown) => {
              this.error.set(apiErrorMessage(e, 'We could not load the products.'));
              return of([] as ProductListItem[]);
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((items) => {
        this.items.set(items);
        this.loading.set(false);
      });
  }

  protected update(changes: Record<string, string | number | null>): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: changes, queryParamsHandling: 'merge', replaceUrl: true });
  }

  protected onPage(event: PageEvent): void {
    this.update({ page: event.pageIndex === 0 ? null : event.pageIndex + 1 });
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  protected clearFilters(): void {
    this.update({ q: null, category: null, page: null });
  }
}
