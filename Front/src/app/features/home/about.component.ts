import { Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { BAKERY } from '../../core/bakery.config';

@Component({
  selector: 'app-about',
  imports: [RouterLink, MatButtonModule, MatIconModule],
  template: `
    <div class="container page about">
      <h1>About {{ bakery.name }}</h1>
      <p class="lead">{{ bakery.tagline }}.</p>
      <div class="surface stack">
        <p>
          We are a small home bakery that believes the best biscuits and cakes come from simple ingredients, patient hands and plenty of
          butter. Every order is baked in small batches, so what you receive is as fresh as it gets.
        </p>
        <p>
          From buttery classics and half-moon biscuits to wholesome oats bakes, chocolate treats and soft cupcakes, our menu grows with the
          recipes our family and customers love most.
        </p>
      </div>
      <div class="values">
        <div class="surface">
          <mat-icon>eco</mat-icon>
          <h3>Honest ingredients</h3>
          <p class="muted">Ingredients are listed on every product so you always know what you are eating.</p>
        </div>
        <div class="surface">
          <mat-icon>tune</mat-icon>
          <h3>Made your way</h3>
          <p class="muted">Where a product allows it, choose sweetness or saltiness and add special instructions.</p>
        </div>
        <div class="surface">
          <mat-icon>favorite</mat-icon>
          <h3>Baked with love</h3>
          <p class="muted">Small batches, careful packing and cash on delivery for a worry-free order.</p>
        </div>
      </div>
      <a mat-flat-button routerLink="/shop">Explore the shop</a>
    </div>
  `,
  styles: `
    .about {
      max-width: 900px;
    }
    .lead {
      font-size: 1.15rem;
      color: var(--bk-caramel);
    }
    .values {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(230px, 1fr));
      gap: 1rem;
      margin: 1.5rem 0;
      mat-icon {
        color: var(--bk-caramel);
        font-size: 32px;
        width: 32px;
        height: 32px;
      }
    }
  `,
})
export class AboutComponent {
  protected readonly bakery = BAKERY;
}
