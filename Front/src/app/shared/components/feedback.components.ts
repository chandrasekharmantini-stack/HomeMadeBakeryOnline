import { Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';

@Component({
  selector: 'app-loading',
  imports: [MatProgressSpinnerModule],
  template: `
    <div class="loading" role="status" aria-live="polite">
      <mat-spinner [diameter]="44" />
      <span class="muted">{{ label() }}</span>
    </div>
  `,
  styles: `
    .loading {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 0.75rem;
      padding: 3rem 1rem;
    }
  `,
})
export class LoadingComponent {
  readonly label = input('Loading…');
}

@Component({
  selector: 'app-error-state',
  imports: [MatButtonModule, MatIconModule],
  template: `
    <div class="alert alert-error" role="alert">
      <mat-icon aria-hidden="true">error_outline</mat-icon>
      <div class="spacer">
        <strong>{{ title() }}</strong>
        <div>{{ message() }}</div>
      </div>
      @if (retryable()) {
        <button mat-stroked-button type="button" (click)="retry.emit()">Try again</button>
      }
    </div>
  `,
})
export class ErrorStateComponent {
  readonly title = input("We couldn't load this");
  readonly message = input.required<string>();
  readonly retryable = input(true);
  readonly retry = output<void>();
}
