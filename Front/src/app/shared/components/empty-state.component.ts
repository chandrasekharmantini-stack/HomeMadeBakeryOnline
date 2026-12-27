import { Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

@Component({
  selector: 'app-empty-state',
  imports: [MatIconModule],
  template: `
    <div class="empty" role="status">
      <mat-icon class="icon" aria-hidden="true">{{ icon() }}</mat-icon>
      <h3>{{ title() }}</h3>
      @if (message()) {
        <p class="muted">{{ message() }}</p>
      }
      <div class="actions"><ng-content /></div>
    </div>
  `,
  styles: `
    .empty {
      text-align: center;
      padding: 3rem 1rem;
      border: 2px dashed var(--bk-border);
      border-radius: var(--bk-radius);
      background: #fffdf8;
    }
    .icon {
      font-size: 56px;
      width: 56px;
      height: 56px;
      color: var(--bk-caramel);
    }
    p {
      max-width: 420px;
      margin: 0 auto 1rem;
    }
    .actions {
      display: flex;
      gap: 0.75rem;
      justify-content: center;
      flex-wrap: wrap;
    }
  `,
})
export class EmptyStateComponent {
  readonly icon = input('bakery_dining');
  readonly title = input.required<string>();
  readonly message = input('');
}
