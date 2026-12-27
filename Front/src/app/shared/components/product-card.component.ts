import { CurrencyPipe } from '@angular/common';
import { Component, computed, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { ProductListItem } from '../models/api.models';
import { ImageUrlPipe } from '../pipes/image-url.pipe';

export const CARD_PREVIEW_LENGTH = 160;

/** Collapses whitespace and cuts at a word boundary with an ellipsis; short text is returned unchanged. */
export function shortPreview(description: string | null | undefined, max = CARD_PREVIEW_LENGTH): string {
  const text = (description ?? '').replace(/\s+/g, ' ').trim();
  if (text.length <= max) return text;
  const cut = text.slice(0, max);
  const lastSpace = cut.lastIndexOf(' ');
  return `${(lastSpace > max * 0.6 ? cut.slice(0, lastSpace) : cut).trimEnd()}…`;
}

@Component({
  selector: 'app-product-card',
  imports: [RouterLink, MatButtonModule, MatIconModule, CurrencyPipe, ImageUrlPipe],
  template: `
    <article class="card" [class.sold-out]="!available()">
      <a class="media" [routerLink]="['/shop', product().id]" [attr.aria-label]="'View ' + product().name">
        <img [src]="product().primaryImageUrl | imageUrl" [alt]="product().name" loading="lazy" />
        @if (!available()) {
          <span class="badge out">Out of stock</span>
        } @else if (lowStock()) {
          <span class="badge low">Only {{ product().availableQuantity }} left</span>
        }
      </a>
      <div class="body">
        <span class="category">{{ product().categoryName }}</span>
        <h3 class="name">
          <a [routerLink]="['/shop', product().id]">{{ product().name }}</a>
        </h3>
        <p class="meta muted">per {{ product().unit }}</p>
        @if (preview(); as text) {
          <p class="preview">{{ text }}</p>
        }
        <div class="foot">
          <span class="price">{{ product().price | currency: 'INR' : 'symbol' : '1.2-2' }}</span>
          <span class="avail" [class.ok]="available()">
            <mat-icon aria-hidden="true">{{ available() ? 'check_circle' : 'remove_circle' }}</mat-icon>
            {{ available() ? 'In stock' : 'Out of stock' }}
          </span>
        </div>
        <div class="actions">
          <a mat-stroked-button [routerLink]="['/shop', product().id]">View Details</a>
          <button mat-flat-button type="button" [disabled]="!available() || adding()" (click)="addToCart.emit(product())">
            <mat-icon>add_shopping_cart</mat-icon>
            Add to Cart
          </button>
        </div>
      </div>
    </article>
  `,
  styles: `
    .card {
      display: flex;
      flex-direction: column;
      height: 100%;
      background: #fff;
      border: 1px solid var(--bk-border);
      border-radius: var(--bk-radius);
      overflow: hidden;
      box-shadow: var(--bk-shadow);
      transition:
        transform 0.2s ease,
        box-shadow 0.2s ease;
      &:hover {
        transform: translateY(-3px);
        box-shadow: 0 12px 28px rgba(90, 56, 37, 0.16);
      }
    }
    .media {
      position: relative;
      display: block;
      aspect-ratio: 4 / 3;
      background: var(--bk-cream-deep);
      img {
        width: 100%;
        height: 100%;
        object-fit: cover;
        display: block;
      }
    }
    .sold-out .media img {
      filter: grayscale(0.7);
      opacity: 0.8;
    }
    .badge {
      position: absolute;
      top: 0.7rem;
      left: 0.7rem;
      padding: 0.2rem 0.7rem;
      border-radius: 999px;
      font-size: 0.75rem;
      font-weight: 600;
      color: #fff;
      &.out {
        background: var(--bk-danger);
      }
      &.low {
        background: var(--bk-warn);
      }
    }
    .body {
      display: flex;
      flex-direction: column;
      gap: 0.3rem;
      padding: 1rem;
      flex: 1;
    }
    .category {
      font-size: 0.72rem;
      letter-spacing: 0.08em;
      text-transform: uppercase;
      color: var(--bk-caramel);
      font-weight: 600;
    }
    .name {
      margin: 0;
      font-size: 1.15rem;
      a {
        color: var(--bk-choc);
      }
    }
    .meta {
      margin: 0;
      font-size: 0.85rem;
    }
    .preview {
      margin: 0.2rem 0 0;
      font-size: 0.85rem;
      line-height: 1.45;
      color: #5d463a;
      display: -webkit-box;
      -webkit-line-clamp: 3;
      line-clamp: 3;
      -webkit-box-orient: vertical;
      overflow: hidden;
      overflow-wrap: anywhere;
    }
    .foot {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-top: 0.4rem;
    }
    .price {
      font-size: 1.2rem;
    }
    .avail {
      display: inline-flex;
      align-items: center;
      gap: 0.2rem;
      font-size: 0.8rem;
      color: var(--bk-danger);
      mat-icon {
        font-size: 16px;
        width: 16px;
        height: 16px;
      }
      &.ok {
        color: var(--bk-success);
      }
    }
    .actions {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.5rem;
      margin-top: auto;
      padding-top: 0.75rem;
      a,
      button {
        padding: 0 0.5rem;
        font-size: 0.8rem;
      }
    }
  `,
})
export class ProductCardComponent {
  readonly product = input.required<ProductListItem>();
  readonly adding = input(false);
  readonly addToCart = output<ProductListItem>();

  protected readonly available = computed(() => this.product().isAvailable && this.product().inStock);
  protected readonly lowStock = computed(() => this.available() && this.product().availableQuantity <= 5);
  /** Short plain-text teaser for the card only; the details page always shows the full description. */
  protected readonly preview = computed(() => shortPreview(this.product().description));
}
