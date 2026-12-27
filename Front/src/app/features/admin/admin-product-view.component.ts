import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { ProductService } from '../../core/services/product.service';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { Product } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { StockDialogComponent, StockDialogData } from './stock-dialog.component';

@Component({
  selector: 'app-admin-product-view',
  imports: [
    RouterLink,
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatChipsModule,
    MatIconModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    ImageUrlPipe,
  ],
  template: `
    @if (loading()) {
      <app-loading label="Loading product…" />
    } @else if (error()) {
      <app-error-state [message]="error()!" (retry)="load()" />
    } @else if (product(); as p) {
      <app-page-header [title]="p.name" [subtitle]="p.categoryName">
        <a mat-stroked-button routerLink="/admin/products"><mat-icon>arrow_back</mat-icon>Back</a>
        <button mat-stroked-button type="button" (click)="openStock(p)"><mat-icon>inventory</mat-icon>Update stock</button>
        <a mat-flat-button [routerLink]="['/admin/products', p.id, 'edit']"><mat-icon>edit</mat-icon>Edit</a>
      </app-page-header>

      <div class="cols">
        <section class="surface">
          <div class="images">
            @for (img of p.images; track img.id) {
              <img [src]="img.url | imageUrl" [alt]="p.name" [class.main]="img.isPrimary" />
            } @empty {
              <img src="placeholder-product.svg" alt="No image" />
            }
          </div>
        </section>

        <section class="surface">
          <dl class="facts">
            <dt>Price</dt>
            <dd class="price">{{ p.price | currency: 'INR' : 'symbol' : '1.2-2' }} / {{ p.unit }}</dd>
            <dt>Available quantity</dt>
            <dd>{{ p.availableQuantity }}</dd>
            <dt>Status</dt>
            <dd>{{ !p.isAvailable ? 'Inactive' : p.inStock ? 'Available' : 'Out of stock' }}</dd>
            <dt>Special instructions</dt>
            <dd>{{ p.allowSpecialInstructions ? 'Allowed' : 'Not allowed' }}</dd>
            <dt>Last updated</dt>
            <dd>{{ p.updatedAt | date: 'medium' }}</dd>
          </dl>
          @if (p.description) {
            <h3>Description</h3>
            <p class="description">{{ p.description }}</p>
          }
          <h3>Ingredients</h3>
          @if (p.ingredients.length) {
            <mat-chip-set aria-label="Ingredients">
              @for (i of p.ingredients; track $index) {
                <mat-chip disableRipple>{{ i }}</mat-chip>
              }
            </mat-chip-set>
          } @else {
            <p class="muted">None listed.</p>
          }
        </section>
      </div>

      <section class="surface groups">
        <h3>Customisation options</h3>
        @for (g of p.customisationGroups; track g.id) {
          <div class="group">
            <strong>{{ g.name }}</strong>
            <span class="muted"> · {{ g.isRequired ? 'Required' : 'Optional' }}</span>
            <mat-chip-set [attr.aria-label]="g.name + ' options'">
              @for (o of g.options; track o.id) {
                <mat-chip disableRipple [class.off]="!o.isActive">{{ o.name }}{{ o.isActive ? '' : ' (hidden)' }}</mat-chip>
              }
            </mat-chip-set>
          </div>
        } @empty {
          <p class="muted">This product offers no customisation.</p>
        }
      </section>
    }
  `,
  styles: `
    .cols {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 1rem;
      margin-bottom: 1rem;
      @media (max-width: 860px) {
        grid-template-columns: 1fr;
      }
    }
    .images {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(150px, 1fr));
      gap: 0.75rem;
      img {
        width: 100%;
        aspect-ratio: 1;
        object-fit: cover;
        border-radius: 12px;
        border: 2px solid transparent;
        &.main {
          border-color: var(--bk-choc);
        }
      }
    }
    .facts {
      display: grid;
      grid-template-columns: auto 1fr;
      gap: 0.4rem 1.25rem;
      dt {
        color: #6e5546;
      }
      dd {
        margin: 0;
      }
    }
    .group {
      margin-bottom: 1rem;
    }
    .description {
      white-space: pre-line;
      overflow-wrap: anywhere;
      line-height: 1.7;
    }
    .off {
      opacity: 0.55;
    }
  `,
})
export class AdminProductViewComponent {
  private readonly products = inject(ProductService);
  private readonly dialog = inject(MatDialog);
  private readonly destroyRef = inject(DestroyRef);

  readonly id = input.required<string>();

  protected readonly product = signal<Product | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      this.id();
      this.load();
    });
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.products
      .get(Number(this.id()))
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (p) => {
          this.product.set(p);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.error.set(apiErrorMessage(e, 'We could not load this product.'));
        },
      });
  }

  protected openStock(p: Product): void {
    const data: StockDialogData = { productId: p.id, name: p.name, unit: p.unit, availableQuantity: p.availableQuantity };
    this.dialog
      .open<StockDialogComponent, StockDialogData, Product>(StockDialogComponent, { data })
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((updated) => {
        if (updated) this.product.set(updated);
      });
  }
}
