import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { BAKERY } from '../../core/bakery.config';
import { ProductService } from '../../core/services/product.service';
import { QuickAddService } from '../../core/services/quick-add.service';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { ProductCardComponent } from '../../shared/components/product-card.component';
import { Category, ProductListItem } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { forkJoin } from 'rxjs';

@Component({
  selector: 'app-home',
  imports: [
    RouterLink,
    MatButtonModule,
    MatIconModule,
    ProductCardComponent,
    LoadingComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    ImageUrlPipe,
  ],
  template: `
    <section class="hero">
      <div class="container hero-grid">
        <div class="hero-copy">
          <span class="eyebrow">Small-batch · Homemade · Fresh</span>
          <h1>Biscuits &amp; cakes baked with love, delivered to your door</h1>
          <p>{{ bakery.tagline }}. No premixes, no shortcuts – just butter, flour and a lot of patience.</p>
          <div class="row">
            <a mat-flat-button routerLink="/shop" class="cta"><mat-icon>storefront</mat-icon>Shop now</a>
            <a mat-stroked-button routerLink="/about">Our story</a>
          </div>
        </div>
        <div class="hero-art" aria-hidden="true">
          @for (p of heroProducts(); track p.id) {
            <img [src]="p.primaryImageUrl | imageUrl" [alt]="p.name" />
          } @empty {
            <img src="placeholder-product.svg" alt="" />
          }
        </div>
      </div>
    </section>

    <section class="section container">
      <h2>Shop by category</h2>
      @if (categories().length) {
        <div class="cats">
          @for (c of categories(); track c.id) {
            <a class="cat" [routerLink]="['/shop']" [queryParams]="{ category: c.id }">
              <mat-icon aria-hidden="true">{{ iconFor(c.name) }}</mat-icon>
              <span>{{ c.name }}</span>
            </a>
          }
        </div>
      } @else if (!loading()) {
        <p class="muted">Categories will appear here soon.</p>
      }
    </section>

    <section class="section container">
      <div class="row head">
        <h2>Featured products</h2>
        <span class="spacer"></span>
        <a routerLink="/shop">View all <mat-icon class="inline">arrow_forward</mat-icon></a>
      </div>
      @if (loading()) {
        <app-loading label="Fetching fresh bakes…" />
      } @else if (error()) {
        <app-error-state [message]="error()!" (retry)="load()" />
      } @else if (featured().length === 0) {
        <app-empty-state title="Our oven is warming up" message="New products will be listed here shortly.">
          <a mat-flat-button routerLink="/shop">Visit the shop</a>
        </app-empty-state>
      } @else {
        <div class="grid-products">
          @for (p of featured(); track p.id) {
            <app-product-card [product]="p" [adding]="quickAdd.addingProductId() === p.id" (addToCart)="quickAdd.add($event)" />
          }
        </div>
      }
    </section>

    @if (popular().length) {
      <section class="section popular">
        <div class="container">
          <h2>Popular biscuits</h2>
          <p class="muted">Crunchy, buttery, and always baked to order.</p>
          <div class="grid-products">
            @for (p of popular(); track p.id) {
              <app-product-card [product]="p" [adding]="quickAdd.addingProductId() === p.id" (addToCart)="quickAdd.add($event)" />
            }
          </div>
        </div>
      </section>
    }

    <section class="section container intro">
      <div>
        <h2>From our home kitchen to yours</h2>
        <p>
          {{ bakery.name }} began with a family recipe book and a love for sharing. Every batch is mixed, shaped and baked by hand in small
          quantities, so what reaches you is always fresh.
        </p>
        <ul class="points">
          <li><mat-icon>eco</mat-icon>Simple, honest ingredients</li>
          <li><mat-icon>tune</mat-icon>Customise sweetness and saltiness to your taste</li>
          <li><mat-icon>local_shipping</mat-icon>Cash on delivery to your doorstep</li>
        </ul>
        <a mat-stroked-button routerLink="/about">Read more about us</a>
      </div>
    </section>
  `,
  styles: `
    .hero {
      background: linear-gradient(135deg, #f6e8d2 0%, #fffaf1 55%, #f1dcc2 100%);
      border-bottom: 1px solid var(--bk-border);
    }
    .hero-grid {
      display: grid;
      grid-template-columns: 1.1fr 1fr;
      gap: 2rem;
      align-items: center;
      padding-top: 3rem;
      padding-bottom: 3rem;
      @media (max-width: 860px) {
        grid-template-columns: 1fr;
      }
    }
    .eyebrow {
      text-transform: uppercase;
      letter-spacing: 0.16em;
      font-size: 0.75rem;
      font-weight: 600;
      color: var(--bk-caramel);
    }
    .hero-copy p {
      font-size: 1.05rem;
      max-width: 520px;
      margin: 0.5rem 0 1.5rem;
    }
    .cta {
      height: 48px;
    }
    .hero-art {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.75rem;
      img {
        width: 100%;
        aspect-ratio: 1;
        object-fit: cover;
        border-radius: 22px;
        box-shadow: var(--bk-shadow);
        border: 4px solid #fff;
      }
      img:first-child {
        grid-row: span 2;
        aspect-ratio: auto;
        height: 100%;
      }
    }
    .cats {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(170px, 1fr));
      gap: 1rem;
    }
    .cat {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 0.5rem;
      padding: 1.25rem 0.5rem;
      border-radius: var(--bk-radius);
      background: #fff;
      border: 1px solid var(--bk-border);
      color: var(--bk-choc);
      font-weight: 500;
      text-align: center;
      transition:
        background 0.2s,
        transform 0.2s;
      &:hover {
        background: var(--bk-cream-deep);
        transform: translateY(-2px);
        text-decoration: none;
      }
      mat-icon {
        font-size: 36px;
        width: 36px;
        height: 36px;
        color: var(--bk-caramel);
      }
    }
    .head {
      margin-bottom: 1rem;
    }
    .inline {
      vertical-align: middle;
      font-size: 18px;
    }
    .popular {
      background: #fbf0de;
      border-top: 1px solid var(--bk-border);
      border-bottom: 1px solid var(--bk-border);
    }
    .intro {
      max-width: 760px;
      text-align: center;
    }
    .points {
      list-style: none;
      padding: 0;
      margin: 1.25rem auto;
      display: grid;
      gap: 0.6rem;
      justify-content: center;
      text-align: left;
      li {
        display: flex;
        gap: 0.6rem;
        align-items: center;
      }
      mat-icon {
        color: var(--bk-caramel);
      }
    }
  `,
})
export class HomeComponent implements OnInit {
  private readonly products = inject(ProductService);
  protected readonly quickAdd = inject(QuickAddService);
  protected readonly bakery = BAKERY;

  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly categories = signal<Category[]>([]);
  private readonly all = signal<ProductListItem[]>([]);

  protected readonly featured = computed(() => this.all().slice(0, 4));
  protected readonly heroProducts = computed(() => this.all().filter((p) => p.primaryImageUrl).slice(0, 3));
  protected readonly popular = computed(() => {
    const featuredIds = new Set(this.featured().map((p) => p.id));
    const biscuits = this.all().filter((p) => /biscuit/i.test(p.categoryName));
    const fresh = biscuits.filter((p) => !featuredIds.has(p.id));
    return (fresh.length >= 2 ? fresh : biscuits).slice(0, 4);
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    forkJoin({ categories: this.products.categories(), page: this.products.list({ page: 1, pageSize: 24 }) }).subscribe({
      next: ({ categories, page }) => {
        this.categories.set(categories);
        this.all.set(page.items);
        this.loading.set(false);
      },
      error: (e: unknown) => {
        this.error.set(apiErrorMessage(e, 'Could not load our bakes right now.'));
        this.loading.set(false);
      },
    });
  }

  protected iconFor(name: string): string {
    if (/cupcake|cake/i.test(name)) return 'cake';
    if (/chocolate/i.test(name)) return 'cookie';
    return 'bakery_dining';
  }
}
