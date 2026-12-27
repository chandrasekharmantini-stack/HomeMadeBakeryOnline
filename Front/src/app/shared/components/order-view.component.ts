import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { Order } from '../models/api.models';
import { ORDER_FLOW, ORDER_STATUS_ICONS, ORDER_STATUS_LABELS } from '../models/order-status';
import { StatusChipComponent } from './status-chip.component';

/** Read-only order presentation shared by the customer and admin detail pages. */
@Component({
  selector: 'app-order-view',
  imports: [CurrencyPipe, DatePipe, MatIconModule, StatusChipComponent],
  template: `
    <section class="surface head">
      <div>
        <div class="muted small">Order number</div>
        <h2 class="num">{{ order().orderNumber }}</h2>
        <div class="muted">Placed on {{ order().orderDate | date: 'medium' }}</div>
      </div>
      <div class="chips">
        <app-status-chip [status]="order().orderStatus" />
        <span class="pay">Payment: {{ paymentLabel() }} · {{ order().paymentStatus }}</span>
      </div>
    </section>

    <section class="surface" aria-label="Order progress">
      @if (order().orderStatus === 'Cancelled') {
        <div class="alert alert-error" role="status"><mat-icon>cancel</mat-icon>This order was cancelled.</div>
      } @else {
        <ol class="timeline">
          @for (s of flow; track s; let i = $index) {
            <li [class.done]="i < currentIndex()" [class.current]="i === currentIndex()">
              <span class="dot"><mat-icon aria-hidden="true">{{ i < currentIndex() ? 'check' : icons[s] }}</mat-icon></span>
              <span class="label">{{ labels[s] }}</span>
            </li>
          }
        </ol>
      }
    </section>

    <div class="cols">
      <section class="surface" aria-labelledby="items-h">
        <h3 id="items-h">Items</h3>
        <ul class="items">
          @for (i of order().items; track $index) {
            <li>
              <div class="info">
                <strong>{{ i.productName }}</strong>
                <span class="muted">{{ i.quantity }} × {{ i.unitPrice | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
                @for (c of i.customisations; track c.group) {
                  <small><strong>{{ c.group }}:</strong> {{ c.option }}</small>
                }
                @if (i.specialInstructions) {
                  <small class="note"><mat-icon>edit_note</mat-icon>{{ i.specialInstructions }}</small>
                }
              </div>
              <span class="price">{{ i.lineTotal | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
            </li>
          }
        </ul>
        <dl class="totals">
          <dt>Subtotal</dt>
          <dd>{{ order().subTotal | currency: 'INR' : 'symbol' : '1.2-2' }}</dd>
          <dt>Delivery charges</dt>
          <dd>{{ order().deliveryCharge === 0 ? 'Free' : (order().deliveryCharge | currency: 'INR' : 'symbol' : '1.2-2') }}</dd>
          <dt class="grand">Total</dt>
          <dd class="grand">{{ order().totalAmount | currency: 'INR' : 'symbol' : '1.2-2' }}</dd>
        </dl>
      </section>

      <div class="stack">
        @if (showCustomer()) {
          <section class="surface" aria-labelledby="cust-h">
            <h3 id="cust-h">Customer</h3>
            <p class="line"><mat-icon>person</mat-icon>{{ order().customer.name }}</p>
            <p class="line"><mat-icon>call</mat-icon><a [href]="'tel:' + order().customer.mobileNumber">{{ order().customer.mobileNumber }}</a></p>
            <p class="line"><mat-icon>mail</mat-icon><a [href]="'mailto:' + order().customer.email">{{ order().customer.email }}</a></p>
          </section>
        }
        <section class="surface" aria-labelledby="addr-h">
          <h3 id="addr-h">Delivery address</h3>
          @if (order().deliveryAddress; as a) {
            <address>
              <strong>{{ a.addressType }}</strong><br />
              {{ a.addressLine1 }}<br />
              @if (a.addressLine2) {
                {{ a.addressLine2 }}<br />
              }
              {{ a.city }}, {{ a.state }} – {{ a.pincode }}
              @if (a.landmark) {
                <br /><span class="muted">Landmark: {{ a.landmark }}</span>
              }
            </address>
          } @else {
            <p class="muted">No address recorded.</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .head {
      display: flex;
      justify-content: space-between;
      gap: 1rem;
      flex-wrap: wrap;
      align-items: center;
    }
    .num {
      margin: 0;
    }
    .small {
      font-size: 0.8rem;
    }
    .chips {
      display: flex;
      flex-direction: column;
      align-items: flex-end;
      gap: 0.4rem;
    }
    .pay {
      font-size: 0.85rem;
      color: #6e5546;
    }
    .timeline {
      list-style: none;
      display: flex;
      justify-content: space-between;
      margin: 0;
      padding: 0;
      overflow-x: auto;
      gap: 0.5rem;
      li {
        flex: 1;
        min-width: 78px;
        display: flex;
        flex-direction: column;
        align-items: center;
        gap: 0.4rem;
        text-align: center;
        font-size: 0.78rem;
        color: #9a826f;
        position: relative;
        &:not(:last-child)::after {
          content: '';
          position: absolute;
          top: 17px;
          left: calc(50% + 20px);
          right: calc(-50% + 20px);
          height: 3px;
          background: var(--bk-border);
        }
        &.done:not(:last-child)::after {
          background: var(--bk-success);
        }
      }
    }
    .dot {
      width: 36px;
      height: 36px;
      border-radius: 50%;
      display: grid;
      place-items: center;
      background: #f1e5d2;
      mat-icon {
        font-size: 20px;
        width: 20px;
        height: 20px;
      }
    }
    .done {
      color: var(--bk-success);
      .dot {
        background: #dcf3dd;
      }
    }
    .current {
      color: var(--bk-choc);
      font-weight: 600;
      .dot {
        background: var(--bk-choc);
        color: #fffaf1;
      }
    }
    .cols {
      display: grid;
      grid-template-columns: 1.6fr 1fr;
      gap: 1rem;
      align-items: start;
      @media (max-width: 860px) {
        grid-template-columns: 1fr;
      }
    }
    .items {
      list-style: none;
      padding: 0;
      margin: 0;
      li {
        display: flex;
        justify-content: space-between;
        gap: 1rem;
        padding: 0.7rem 0;
        border-bottom: 1px solid var(--bk-border);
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
    .totals {
      display: grid;
      grid-template-columns: 1fr auto;
      gap: 0.4rem 1rem;
      margin: 1rem 0 0;
      dt,
      dd {
        margin: 0;
      }
      .grand {
        font-weight: 700;
        font-size: 1.1rem;
        border-top: 1px dashed var(--bk-border);
        padding-top: 0.5rem;
      }
    }
    .line {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      margin: 0.3rem 0;
      mat-icon {
        color: var(--bk-caramel);
        font-size: 20px;
        width: 20px;
        height: 20px;
      }
    }
    address {
      font-style: normal;
      line-height: 1.55;
    }
    h3 {
      margin-bottom: 0.75rem;
    }
  `,
})
export class OrderViewComponent {
  readonly order = input.required<Order>();
  readonly showCustomer = input(false);

  protected readonly flow = ORDER_FLOW;
  protected readonly icons = ORDER_STATUS_ICONS;
  protected readonly labels = ORDER_STATUS_LABELS;
  protected readonly currentIndex = computed(() => ORDER_FLOW.indexOf(this.order().orderStatus));
  protected readonly paymentLabel = computed(() => (this.order().paymentMethod === 'CashOnDelivery' ? 'Cash on delivery' : this.order().paymentMethod));
}
