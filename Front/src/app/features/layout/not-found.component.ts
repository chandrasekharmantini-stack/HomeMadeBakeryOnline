import { Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { EmptyStateComponent } from '../../shared/components/empty-state.component';

@Component({
  selector: 'app-not-found',
  imports: [RouterLink, MatButtonModule, EmptyStateComponent],
  template: `
    <div class="container page">
      <app-empty-state icon="search_off" title="We couldn't find that page" message="The page may have moved or never existed.">
        <a mat-flat-button routerLink="/">Back to home</a>
        <a mat-stroked-button routerLink="/shop">Browse the shop</a>
      </app-empty-state>
    </div>
  `,
})
export class NotFoundComponent {}
