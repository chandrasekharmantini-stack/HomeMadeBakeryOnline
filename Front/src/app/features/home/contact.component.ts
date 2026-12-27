import { Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { BAKERY } from '../../core/bakery.config';

/** The API has no contact-form endpoint, so this page lists contact details only. */
@Component({
  selector: 'app-contact',
  imports: [RouterLink, MatButtonModule, MatIconModule],
  template: `
    <div class="container page contact">
      <h1>Contact Us</h1>
      <p class="muted">Questions about an order, custom cakes or bulk requests? We'd love to hear from you.</p>
      <div class="cards">
        <div class="surface">
          <mat-icon>call</mat-icon>
          <h3>Call or WhatsApp</h3>
          <a [href]="'tel:' + phoneDigits">{{ bakery.phone }}</a>
        </div>
        <div class="surface">
          <mat-icon>mail</mat-icon>
          <h3>Email</h3>
          <a [href]="'mailto:' + bakery.email">{{ bakery.email }}</a>
        </div>
        <div class="surface">
          <mat-icon>schedule</mat-icon>
          <h3>Opening hours</h3>
          <p>{{ bakery.hours }}</p>
        </div>
        <div class="surface">
          <mat-icon>location_on</mat-icon>
          <h3>Kitchen</h3>
          <p>{{ bakery.address }}</p>
        </div>
      </div>
      <a mat-flat-button routerLink="/shop">Start shopping</a>
    </div>
  `,
  styles: `
    .contact {
      max-width: 900px;
    }
    .cards {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(250px, 1fr));
      gap: 1rem;
      margin: 1.5rem 0;
      mat-icon {
        color: var(--bk-caramel);
        font-size: 32px;
        width: 32px;
        height: 32px;
      }
      p {
        margin: 0;
      }
    }
  `,
})
export class ContactComponent {
  protected readonly bakery = BAKERY;
  protected readonly phoneDigits = BAKERY.phone.replace(/[^\d+]/g, '');
}
