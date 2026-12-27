import { CurrencyPipe } from '@angular/common';
import { Component, DestroyRef, computed, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormRecord, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatRadioModule } from '@angular/material/radio';
import { Router, RouterLink } from '@angular/router';
import { MAX_QUANTITY_PER_LINE, MAX_SPECIAL_INSTRUCTIONS } from '../../core/bakery.config';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProductService } from '../../core/services/product.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { QuantitySelectorComponent } from '../../shared/components/quantity-selector.component';
import { CustomisationGroup, Product } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage } from '../../shared/utils/api-error';

@Component({
  selector: 'app-product-detail',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    CurrencyPipe,
    MatButtonModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatRadioModule,
    QuantitySelectorComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    ImageUrlPipe,
  ],
  template: `
    <div class="container page">
      <a routerLink="/shop" class="back"><mat-icon>arrow_back</mat-icon>Back to shop</a>

      @if (loading()) {
        <app-loading label="Loading product…" />
      } @else if (notFound()) {
        <app-empty-state icon="search_off" title="Product not found" message="This product may no longer be available.">
          <a mat-flat-button routerLink="/shop">Browse the shop</a>
        </app-empty-state>
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (product(); as p) {
        <div class="layout">
          <section class="gallery" aria-label="Product images">
            <div class="main">
              <img [src]="selectedImage() | imageUrl" [alt]="p.name" />
            </div>
            @if (p.images.length > 1) {
              <div class="thumbs">
                @for (img of p.images; track img.id) {
                  <button
                    type="button"
                    [class.on]="img.url === selectedImage()"
                    [attr.aria-label]="'Show image ' + ($index + 1)"
                    (click)="selectedImage.set(img.url)"
                  >
                    <img [src]="img.url | imageUrl" alt="" />
                  </button>
                }
              </div>
            }
          </section>

          <section class="info">
            <span class="category">{{ p.categoryName }}</span>
            <h1>{{ p.name }}</h1>
            <div class="price-row">
              <span class="price big">{{ p.price | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
              <span class="muted">per {{ p.unit }}</span>
            </div>
            <p class="stock" [class.ok]="inStock()">
              <mat-icon aria-hidden="true">{{ inStock() ? 'check_circle' : 'remove_circle' }}</mat-icon>
              @if (inStock()) {
                In stock – {{ p.availableQuantity }} available
              } @else {
                Currently out of stock
              }
            </p>

            @if (p.description) {
              <p class="desc">{{ p.description }}</p>
            }

            @if (p.ingredients.length) {
              <h3>Ingredients</h3>
              <mat-chip-set aria-label="Ingredients">
                @for (i of p.ingredients; track $index) {
                  <mat-chip disableRipple>{{ i }}</mat-chip>
                }
              </mat-chip-set>
            }

            <form class="order" [formGroup]="optionsForm" (ngSubmit)="addToCart()" novalidate>
              @for (g of groups(); track g.id) {
                <fieldset class="group">
                  <legend>
                    {{ g.name }}
                    @if (g.isRequired) {
                      <span class="req">Required</span>
                    }
                  </legend>
                  <mat-radio-group [formControl]="control(g)" [attr.aria-label]="g.name">
                    @if (!g.isRequired) {
                      <mat-radio-button [value]="null">No preference</mat-radio-button>
                    }
                    @for (o of g.options; track o.id) {
                      <mat-radio-button [value]="o.id">{{ o.name }}</mat-radio-button>
                    }
                  </mat-radio-group>
                  @if (control(g).touched && control(g).hasError('required')) {
                    <small class="err">Please choose an option for {{ g.name }}.</small>
                  }
                </fieldset>
              }

              @if (p.allowSpecialInstructions) {
                <mat-form-field appearance="outline">
                  <mat-label>Special instructions</mat-label>
                  <textarea
                    matInput
                    rows="3"
                    [formControl]="instructions"
                    [maxlength]="maxInstructions"
                    placeholder="Anything we should know?"
                  ></textarea>
                  <mat-hint align="end">{{ instructions.value.length }}/{{ maxInstructions }}</mat-hint>
                </mat-form-field>
              }

              <div class="buy">
                <app-quantity-selector [(value)]="quantity" [max]="maxQuantity()" [disabled]="!inStock()" />
                <button mat-flat-button type="submit" class="add" [disabled]="!inStock() || adding()">
                  @if (adding()) {
                    <mat-spinner [diameter]="20" />
                  } @else {
                    <ng-container>
                      <mat-icon>add_shopping_cart</mat-icon>
                      {{ inStock() ? 'Add to Cart' : 'Out of stock' }}
                    </ng-container>
                  }
                </button>
              </div>
              @if (inStock() && quantity() >= maxQuantity()) {
                <small class="muted">Maximum available quantity selected.</small>
              }
            </form>
          </section>
        </div>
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
    .layout {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 2rem;
      @media (max-width: 860px) {
        grid-template-columns: 1fr;
      }
    }
    .main {
      aspect-ratio: 4 / 3;
      border-radius: var(--bk-radius);
      overflow: hidden;
      border: 1px solid var(--bk-border);
      background: var(--bk-cream-deep);
      img {
        width: 100%;
        height: 100%;
        object-fit: cover;
        display: block;
      }
    }
    .thumbs {
      display: flex;
      gap: 0.5rem;
      margin-top: 0.75rem;
      flex-wrap: wrap;
      button {
        padding: 0;
        width: 72px;
        height: 72px;
        border: 2px solid transparent;
        border-radius: 12px;
        overflow: hidden;
        cursor: pointer;
        background: none;
        &.on {
          border-color: var(--bk-choc);
        }
        img {
          width: 100%;
          height: 100%;
          object-fit: cover;
        }
      }
    }
    .category {
      text-transform: uppercase;
      letter-spacing: 0.1em;
      font-size: 0.75rem;
      color: var(--bk-caramel);
      font-weight: 600;
    }
    .price-row {
      display: flex;
      align-items: baseline;
      gap: 0.5rem;
    }
    .big {
      font-size: 1.8rem;
    }
    .stock {
      display: flex;
      align-items: center;
      gap: 0.3rem;
      color: var(--bk-danger);
      &.ok {
        color: var(--bk-success);
      }
    }
    .desc {
      line-height: 1.7;
      white-space: pre-line;
      overflow-wrap: anywhere;
    }
    .order {
      margin-top: 1.5rem;
      padding-top: 1rem;
      border-top: 1px solid var(--bk-border);
    }
    .group {
      border: 1px solid var(--bk-border);
      border-radius: 12px;
      margin: 0 0 1rem;
      padding: 0.5rem 1rem 0.75rem;
      legend {
        padding: 0 0.4rem;
        font-weight: 600;
      }
      mat-radio-group {
        display: flex;
        flex-wrap: wrap;
        column-gap: 1rem;
      }
    }
    .req {
      font-size: 0.7rem;
      margin-left: 0.4rem;
      color: var(--bk-danger);
      font-weight: 500;
    }
    .err {
      color: var(--bk-danger);
    }
    .buy {
      display: flex;
      align-items: center;
      gap: 1rem;
      flex-wrap: wrap;
    }
    .add {
      height: 48px;
      flex: 1;
      min-width: 180px;
    }
  `,
})
export class ProductDetailComponent {
  private readonly products = inject(ProductService);
  private readonly cart = inject(CartService);
  private readonly auth = inject(AuthService);
  private readonly notifier = inject(NotificationService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  /** Bound from the `:id` route parameter. */
  readonly id = input.required<string>();

  protected readonly maxInstructions = MAX_SPECIAL_INSTRUCTIONS;
  protected readonly product = signal<Product | null>(null);
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly adding = signal(false);
  protected readonly selectedImage = signal<string | null>(null);
  protected readonly quantity = signal(1);

  protected readonly optionsForm = new FormRecord<FormControl<number | null>>({});
  protected readonly instructions = new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MAX_SPECIAL_INSTRUCTIONS)] });

  /** Only groups that currently offer at least one active option are shown. */
  protected readonly groups = computed<CustomisationGroup[]>(() =>
    (this.product()?.customisationGroups ?? [])
      .map((g) => ({ ...g, options: g.options.filter((o) => o.isActive).sort((a, b) => a.sortOrder - b.sortOrder) }))
      .filter((g) => g.options.length > 0)
      .sort((a, b) => a.sortOrder - b.sortOrder),
  );
  protected readonly inStock = computed(() => {
    const p = this.product();
    return !!p && p.isAvailable && p.inStock && p.availableQuantity > 0;
  });
  protected readonly maxQuantity = computed(() => Math.max(1, Math.min(this.product()?.availableQuantity ?? 1, MAX_QUANTITY_PER_LINE)));

  constructor() {
    effect(() => {
      this.id();
      this.load();
    });
  }

  protected load(): void {
    const id = Number(this.id());
    if (!Number.isInteger(id) || id <= 0) {
      this.loading.set(false);
      this.notFound.set(true);
      return;
    }
    this.loading.set(true);
    this.notFound.set(false);
    this.error.set(null);
    this.products
      .get(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (product) => {
          this.product.set(product);
          this.buildForm(product);
          const primary = product.images.find((i) => i.isPrimary) ?? product.images[0];
          this.selectedImage.set(primary?.url ?? null);
          this.quantity.set(1);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          if ((e as { status?: number }).status === 404) this.notFound.set(true);
          else this.error.set(apiErrorMessage(e, 'We could not load this product.'));
        },
      });
  }

  protected control(group: CustomisationGroup): FormControl<number | null> {
    return this.optionsForm.controls[`g${group.id}`];
  }

  protected addToCart(): void {
    const product = this.product();
    if (!product) return;
    this.optionsForm.markAllAsTouched();
    if (this.optionsForm.invalid || this.instructions.invalid) return;

    if (!this.auth.isLoggedIn()) {
      this.notifier.info('Please sign in to add items to your cart.');
      void this.router.navigate(['/login'], { queryParams: { returnUrl: this.router.url } });
      return;
    }
    if (!this.auth.isCustomer()) {
      this.notifier.info('Admin accounts cannot place orders. Use a customer account to shop.');
      return;
    }

    const optionIds = Object.values(this.optionsForm.getRawValue()).filter((v): v is number => v !== null);
    const notes = product.allowSpecialInstructions ? this.instructions.value.trim() : '';
    this.adding.set(true);
    this.cart
      .add({
        productId: product.id,
        quantity: this.quantity(),
        optionIds,
        specialInstructions: notes || null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.adding.set(false);
          this.notifier.success(`${product.name} added to your cart.`);
        },
        error: (e: unknown) => {
          this.adding.set(false);
          this.notifier.error(apiErrorMessage(e, 'Could not add this item to your cart.'));
        },
      });
  }

  private buildForm(product: Product): void {
    for (const name of Object.keys(this.optionsForm.controls)) this.optionsForm.removeControl(name);
    this.instructions.reset('');
    for (const group of this.groups()) {
      this.optionsForm.addControl(
        `g${group.id}`,
        new FormControl<number | null>(null, group.isRequired ? [Validators.required] : []),
      );
    }
    if (!product.allowSpecialInstructions) this.instructions.reset('');
  }
}
