import { CurrencyPipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatRadioModule } from '@angular/material/radio';
import { Router, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AddressService } from '../../core/services/address.service';
import { CartService } from '../../core/services/cart.service';
import { NotificationService } from '../../core/services/notification.service';
import { OrderService } from '../../core/services/order.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { Address, Cart } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { AddressFormComponent } from '../addresses/address-form.component';
import { MAX_ADDRESSES } from '../addresses/addresses.component';

@Component({
  selector: 'app-checkout',
  imports: [
    FormsModule,
    RouterLink,
    CurrencyPipe,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatRadioModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    AddressFormComponent,
    ImageUrlPipe,
  ],
  template: `
    <div class="container page">
      <app-page-header title="Checkout" subtitle="Choose a delivery address and confirm your order" />

      @if (loading()) {
        <app-loading label="Preparing your checkout…" />
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (!cart() || cart()!.items.length === 0) {
        <app-empty-state icon="shopping_cart" title="Your cart is empty" message="Add items to your cart before checking out.">
          <a mat-flat-button routerLink="/shop">Browse the shop</a>
        </app-empty-state>
      } @else {
        @let c = cart()!;
        <div class="layout">
          <div class="stack">
            @if (placeError()) {
              <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ placeError() }}</div>
            }
            @if (c.hasIssues) {
              <div class="alert alert-warn" role="alert">
                <mat-icon>warning_amber</mat-icon>
                <span>Some items in your cart need attention. <a routerLink="/cart">Review your cart</a> before placing the order.</span>
              </div>
            }

            <section class="surface" aria-labelledby="addr-h">
              <h2 id="addr-h"><span class="step">1</span>Delivery address</h2>

              @if (addresses().length) {
                <mat-radio-group class="addr-list" [ngModel]="selectedId()" (ngModelChange)="selectedId.set($event)" aria-labelledby="addr-h">
                  @for (a of addresses(); track a.id) {
                    <label class="addr" [class.on]="a.id === selectedId()">
                      <mat-radio-button [value]="a.id" />
                      <span class="addr-text">
                        <strong>{{ a.addressType }}</strong>
                        @if (a.isDefault) {
                          <em class="badge">Default</em>
                        }
                        <br />
                        {{ a.addressLine1 }}@if (a.addressLine2) {, {{ a.addressLine2 }}}<br />
                        {{ a.city }}, {{ a.state }} – {{ a.pincode }}
                        @if (a.landmark) {
                          <br /><span class="muted">Landmark: {{ a.landmark }}</span>
                        }
                      </span>
                    </label>
                  }
                </mat-radio-group>
              } @else if (!addingNew()) {
                <p class="muted">You have no saved addresses yet. Add one to continue.</p>
              }

              @if (addingNew()) {
                <div class="new-addr">
                  <h3>New delivery address</h3>
                  <app-address-form
                    [defaultByDefault]="addresses().length === 0"
                    [cancellable]="addresses().length > 0"
                    (saved)="onAddressSaved($event)"
                    (cancelled)="addingNew.set(false)"
                  />
                </div>
              } @else {
                <button mat-stroked-button type="button" [disabled]="addresses().length >= maxAddresses" (click)="addingNew.set(true)">
                  <mat-icon>add_location_alt</mat-icon>Add a new address
                </button>
              }
            </section>

            <section class="surface" aria-labelledby="review-h">
              <h2 id="review-h"><span class="step">2</span>Review your order</h2>
              <ul class="lines">
                @for (item of c.items; track item.id) {
                  <li>
                    <img [src]="item.imageUrl | imageUrl" [alt]="item.productName" />
                    <div class="info">
                      <strong>{{ item.productName }}</strong>
                      <span class="muted">{{ item.quantity }} × {{ item.unitPrice | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
                      @for (o of item.customisations; track o.group) {
                        <small><strong>{{ o.group }}:</strong> {{ o.option }}</small>
                      }
                      @if (item.specialInstructions) {
                        <small class="note"><mat-icon>edit_note</mat-icon>{{ item.specialInstructions }}</small>
                      }
                    </div>
                    <span class="price">{{ item.lineTotal | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
                  </li>
                }
              </ul>
              <p class="muted pay"><mat-icon>payments</mat-icon>Payment method: <strong>Cash on delivery</strong></p>
            </section>
          </div>

          <aside class="summary surface" aria-label="Order total">
            <h3>Order total</h3>
            <dl>
              <dt>Subtotal</dt>
              <dd>{{ c.subTotal | currency: 'INR' : 'symbol' : '1.2-2' }}</dd>
              <dt>Delivery charges</dt>
              <dd>{{ c.deliveryCharge === 0 ? 'Free' : (c.deliveryCharge | currency: 'INR' : 'symbol' : '1.2-2') }}</dd>
              <dt class="grand">Total amount</dt>
              <dd class="grand">{{ c.totalAmount | currency: 'INR' : 'symbol' : '1.2-2' }}</dd>
            </dl>
            @if (selectedAddress(); as a) {
              <p class="deliver muted">Delivering to {{ a.city }} – {{ a.pincode }}</p>
            }
            <button mat-flat-button type="button" class="place" [disabled]="!canPlace()" (click)="placeOrder()">
              @if (placing()) {
                <mat-spinner [diameter]="22" />
              } @else {
                Confirm &amp; Place Order
              }
            </button>
            <a mat-button routerLink="/cart">Back to cart</a>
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
    h2 {
      font-size: 1.3rem;
      display: flex;
      align-items: center;
      gap: 0.6rem;
    }
    .step {
      display: inline-grid;
      place-items: center;
      width: 28px;
      height: 28px;
      border-radius: 50%;
      background: var(--bk-choc);
      color: #fffaf1;
      font-family: 'Poppins', sans-serif;
      font-size: 0.9rem;
    }
    .addr-list {
      display: grid;
      gap: 0.75rem;
      margin-bottom: 1rem;
    }
    .addr {
      display: flex;
      gap: 0.5rem;
      align-items: flex-start;
      border: 1px solid var(--bk-border);
      border-radius: 12px;
      padding: 0.75rem;
      cursor: pointer;
      &.on {
        border-color: var(--bk-choc);
        background: #fff8ec;
      }
    }
    .addr-text {
      line-height: 1.5;
      padding-top: 0.5rem;
    }
    .badge {
      font-style: normal;
      font-size: 0.7rem;
      background: var(--bk-choc);
      color: #fffaf1;
      border-radius: 999px;
      padding: 0.05rem 0.55rem;
      margin-left: 0.3rem;
    }
    .new-addr {
      border-top: 1px dashed var(--bk-border);
      padding-top: 1rem;
    }
    .lines {
      list-style: none;
      margin: 0;
      padding: 0;
      li {
        display: grid;
        grid-template-columns: 64px 1fr auto;
        gap: 0.75rem;
        align-items: center;
        padding: 0.6rem 0;
        border-bottom: 1px solid var(--bk-border);
      }
      img {
        width: 64px;
        height: 64px;
        object-fit: cover;
        border-radius: 10px;
      }
    }
    .info {
      display: flex;
      flex-direction: column;
      gap: 0.1rem;
    }
    .note {
      display: flex;
      align-items: center;
      gap: 0.25rem;
      mat-icon {
        font-size: 14px;
        width: 14px;
        height: 14px;
      }
    }
    .pay {
      display: flex;
      align-items: center;
      gap: 0.4rem;
      margin-bottom: 0;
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
      .grand {
        font-weight: 700;
        font-size: 1.1rem;
        padding-top: 0.6rem;
        border-top: 1px dashed var(--bk-border);
      }
      a {
        width: 100%;
      }
    }
    .deliver {
      font-size: 0.85rem;
      margin: 0 0 0.75rem;
    }
    .place {
      width: 100%;
      height: 50px;
      margin-bottom: 0.5rem;
    }
  `,
})
export class CheckoutComponent implements OnInit {
  private readonly cartService = inject(CartService);
  private readonly addressService = inject(AddressService);
  private readonly orders = inject(OrderService);
  private readonly notifier = inject(NotificationService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly maxAddresses = MAX_ADDRESSES;
  protected readonly cart = signal<Cart | null>(null);
  protected readonly addresses = signal<Address[]>([]);
  protected readonly selectedId = signal<number | null>(null);
  protected readonly addingNew = signal(false);
  protected readonly loading = signal(true);
  protected readonly placing = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly placeError = signal('');

  protected readonly selectedAddress = computed(() => this.addresses().find((a) => a.id === this.selectedId()) ?? null);
  protected readonly canPlace = computed(
    () => !this.placing() && !!this.selectedAddress() && !!this.cart()?.items.length && !this.cart()?.hasIssues,
  );

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    forkJoin({ cart: this.cartService.load(), addresses: this.addressService.list() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ cart, addresses }) => {
          this.cart.set(cart);
          this.addresses.set(addresses);
          this.selectedId.set((addresses.find((a) => a.isDefault) ?? addresses[0])?.id ?? null);
          this.addingNew.set(addresses.length === 0);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.error.set(apiErrorMessage(e, 'We could not prepare your checkout.'));
        },
      });
  }

  protected onAddressSaved(address: Address): void {
    this.addressService
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((list) => {
        this.addresses.set(list);
        this.selectedId.set(address.id);
        this.addingNew.set(false);
      });
  }

  protected placeOrder(): void {
    const address = this.selectedAddress();
    if (!address || !this.canPlace()) return;
    this.placeError.set('');
    this.placing.set(true);
    this.orders
      .place(address.id, 'CashOnDelivery')
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          this.placing.set(false);
          this.cartService.reset();
          this.notifier.success(`Order ${order.orderNumber} placed successfully!`);
          void this.router.navigate(['/orders', order.id], { queryParams: { placed: 1 } });
        },
        error: (e: unknown) => {
          this.placing.set(false);
          this.placeError.set(apiErrorMessage(e, 'We could not place your order. Please try again.'));
          this.cartService.load().subscribe({
            next: (cart) => this.cart.set(cart),
            error: () => undefined,
          });
        },
      });
  }
}
