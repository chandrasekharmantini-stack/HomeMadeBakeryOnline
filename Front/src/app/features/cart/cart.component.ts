import { CurrencyPipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { Router } from '@angular/router';
import { MAX_QUANTITY_PER_LINE } from '../../core/bakery.config';
import { CartService } from '../../core/services/cart.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { QuantitySelectorComponent } from '../../shared/components/quantity-selector.component';
import { CartItem } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { filter, switchMap } from 'rxjs';

@Component({
  selector: 'app-cart',
  imports: [
    RouterLink,
    CurrencyPipe,
    MatButtonModule,
    MatIconModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    QuantitySelectorComponent,
    ImageUrlPipe,
  ],
  template: `
    <div class="container page">
      <app-page-header title="Your Cart" subtitle="Review your items before checkout">
        @if (cart()?.items?.length) {
          <button mat-stroked-button type="button" [disabled]="busy()" (click)="clear()"><mat-icon>delete_sweep</mat-icon>Clear cart</button>
        }
      </app-page-header>

      @if (loading()) {
        <app-loading label="Loading your cart…" />
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (!cart() || cart()!.items.length === 0) {
        <app-empty-state icon="shopping_cart" title="Your cart is empty" message="Add some freshly baked goodies to get started.">
          <a mat-flat-button routerLink="/shop">Start shopping</a>
        </app-empty-state>
      } @else {
        @let c = cart()!;
        @if (c.hasIssues) {
          <div class="alert alert-warn" role="alert">
            <mat-icon>warning_amber</mat-icon>
            Some items need your attention before you can check out. Update or remove them below.
          </div>
        }
        <div class="layout">
          <ul class="items" aria-label="Cart items">
            @for (item of c.items; track item.id) {
              <li class="item surface" [class.invalid]="!item.isValid">
                <a [routerLink]="['/shop', item.productId]" class="thumb">
                  <img [src]="item.imageUrl | imageUrl" [alt]="item.productName" />
                </a>
                <div class="details">
                  <a class="name" [routerLink]="['/shop', item.productId]">{{ item.productName }}</a>
                  <span class="muted">{{ item.unitPrice | currency: 'INR' : 'symbol' : '1.2-2' }} per {{ item.unit }}</span>
                  @if (item.customisations.length) {
                    <ul class="opts">
                      @for (o of item.customisations; track o.group) {
                        <li><strong>{{ o.group }}:</strong> {{ o.option }}</li>
                      }
                    </ul>
                  }
                  @if (item.specialInstructions) {
                    <p class="note"><mat-icon>edit_note</mat-icon>{{ item.specialInstructions }}</p>
                  }
                  @for (issue of item.issues; track issue) {
                    <p class="issue"><mat-icon>error_outline</mat-icon>{{ issue }}</p>
                  }
                </div>
                <div class="qty">
                  <app-quantity-selector
                    [value]="item.quantity"
                    [controlled]="true"
                    [max]="maxFor(item)"
                    [disabled]="busy()"
                    (requested)="setQuantity(item, $event)"
                  />
                </div>
                <div class="total">
                  <span class="price">{{ item.lineTotal | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
                  <button mat-icon-button type="button" [disabled]="busy()" [attr.aria-label]="'Remove ' + item.productName" (click)="remove(item)">
                    <mat-icon>delete_outline</mat-icon>
                  </button>
                </div>
              </li>
            }
          </ul>

          <aside class="summary surface" aria-label="Order summary">
            <h3>Order summary</h3>
            <dl>
              <dt>Subtotal ({{ c.itemCount }} item{{ c.itemCount === 1 ? '' : 's' }})</dt>
              <dd>{{ c.subTotal | currency: 'INR' : 'symbol' : '1.2-2' }}</dd>
              <dt>Delivery charges</dt>
              <dd>{{ c.deliveryCharge === 0 ? 'Free' : (c.deliveryCharge | currency: 'INR' : 'symbol' : '1.2-2') }}</dd>
              <dt class="grand">Final amount</dt>
              <dd class="grand">{{ c.totalAmount | currency: 'INR' : 'symbol' : '1.2-2' }}</dd>
            </dl>
            <button mat-flat-button type="button" class="checkout" [disabled]="busy() || c.hasIssues" (click)="checkout()">
              Proceed to Checkout
            </button>
            <a mat-button routerLink="/shop">Continue shopping</a>
            <p class="muted small">Payment: Cash on delivery. Prices and totals are calculated by the bakery's server at checkout.</p>
          </aside>
        </div>
      }
    </div>
  `,
  styles: `
    .layout {
      display: grid;
      grid-template-columns: 1fr 340px;
      gap: 1.5rem;
      align-items: start;
      @media (max-width: 900px) {
        grid-template-columns: 1fr;
      }
    }
    .items {
      list-style: none;
      margin: 0;
      padding: 0;
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .item {
      display: grid;
      grid-template-columns: 96px 1fr auto auto;
      gap: 1rem;
      align-items: center;
      @media (max-width: 640px) {
        grid-template-columns: 80px 1fr;
        .qty,
        .total {
          grid-column: 1 / -1;
          display: flex;
          justify-content: space-between;
          align-items: center;
        }
      }
      &.invalid {
        border-color: #e5a45b;
        background: #fffaf0;
      }
    }
    .thumb img {
      width: 96px;
      height: 96px;
      object-fit: cover;
      border-radius: 12px;
      display: block;
      @media (max-width: 640px) {
        width: 80px;
        height: 80px;
      }
    }
    .details {
      display: flex;
      flex-direction: column;
      gap: 0.2rem;
      min-width: 0;
    }
    .name {
      font-weight: 600;
      color: var(--bk-choc);
    }
    .opts {
      list-style: none;
      padding: 0;
      margin: 0.2rem 0 0;
      font-size: 0.85rem;
    }
    .note,
    .issue {
      display: flex;
      align-items: center;
      gap: 0.3rem;
      margin: 0.2rem 0 0;
      font-size: 0.85rem;
      mat-icon {
        font-size: 16px;
        width: 16px;
        height: 16px;
      }
    }
    .issue {
      color: var(--bk-danger);
    }
    .total {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      min-width: 120px;
      justify-content: flex-end;
    }
    .summary {
      position: sticky;
      top: 90px;
      dl {
        display: grid;
        grid-template-columns: 1fr auto;
        gap: 0.5rem 1rem;
        margin: 1rem 0;
      }
      dt,
      dd {
        margin: 0;
      }
      dd {
        text-align: right;
      }
      .grand {
        font-weight: 700;
        font-size: 1.1rem;
        padding-top: 0.6rem;
        border-top: 1px dashed var(--bk-border);
      }
    }
    .checkout {
      width: 100%;
      height: 48px;
      margin-bottom: 0.5rem;
    }
    .summary a {
      width: 100%;
    }
    .small {
      font-size: 0.8rem;
    }
  `,
})
export class CartComponent implements OnInit {
  private readonly cartService = inject(CartService);
  private readonly notifier = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly cart = this.cartService.cart;
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly hasItems = computed(() => (this.cart()?.items.length ?? 0) > 0);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.cartService
      .load()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.loading.set(false),
        error: (e: unknown) => {
          this.loading.set(false);
          this.error.set(apiErrorMessage(e, 'We could not load your cart.'));
        },
      });
  }

  protected maxFor(item: CartItem): number {
    return Math.max(1, Math.min(item.availableQuantity || 1, MAX_QUANTITY_PER_LINE));
  }

  protected setQuantity(item: CartItem, quantity: number): void {
    if (quantity === item.quantity) return;
    this.run(this.cartService.updateQuantity(item.id, quantity), 'Could not update the quantity.');
  }

  protected remove(item: CartItem): void {
    this.run(this.cartService.remove(item.id), 'Could not remove the item.', `${item.productName} removed from your cart.`);
  }

  protected clear(): void {
    this.confirm
      .confirm({ title: 'Clear your cart?', message: 'All items will be removed from your cart.', confirmLabel: 'Clear cart', destructive: true })
      .pipe(
        filter(Boolean),
        switchMap(() => {
          this.busy.set(true);
          return this.cartService.clear();
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.notifier.success('Your cart has been cleared.');
        },
        error: (e: unknown) => {
          this.busy.set(false);
          this.notifier.error(apiErrorMessage(e, 'Could not clear your cart.'));
        },
      });
  }

  protected checkout(): void {
    void this.router.navigate(['/checkout']);
  }

  private run(request: ReturnType<CartService['remove']>, failure: string, success?: string): void {
    this.busy.set(true);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        if (success) this.notifier.success(success);
      },
      error: (e: unknown) => {
        this.busy.set(false);
        this.notifier.error(apiErrorMessage(e, failure));
        this.cartService.load().subscribe({ error: () => undefined });
      },
    });
  }
}
