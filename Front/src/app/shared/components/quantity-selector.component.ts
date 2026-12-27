import { Component, computed, input, model, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';

@Component({
  selector: 'app-quantity-selector',
  imports: [MatButtonModule, MatIconModule],
  template: `
    <div class="qty" role="group" [attr.aria-label]="label()">
      <button
        mat-icon-button
        type="button"
        aria-label="Decrease quantity"
        [disabled]="disabled() || value() <= min()"
        (click)="change(-1)"
      >
        <mat-icon>remove</mat-icon>
      </button>
      <span class="value" aria-live="polite">{{ value() }}</span>
      <button
        mat-icon-button
        type="button"
        aria-label="Increase quantity"
        [disabled]="disabled() || !canIncrease()"
        (click)="change(1)"
      >
        <mat-icon>add</mat-icon>
      </button>
    </div>
  `,
  styles: `
    .qty {
      display: inline-flex;
      align-items: center;
      border: 1px solid var(--bk-border);
      border-radius: 999px;
      background: #fff;
    }
    .value {
      min-width: 2.2rem;
      text-align: center;
      font-weight: 600;
    }
  `,
})
export class QuantitySelectorComponent {
  readonly value = model(1);
  readonly min = input(1);
  readonly max = input(50);
  readonly disabled = input(false);
  readonly label = input('Quantity');
  /** When true the parent owns the value (e.g. confirmed by the server); the control only requests changes. */
  readonly controlled = input(false);
  readonly requested = output<number>();
  protected readonly canIncrease = computed(() => this.value() < this.max());

  protected change(delta: number): void {
    const next = Math.min(Math.max(this.value() + delta, this.min()), this.max());
    if (next === this.value()) return;
    this.requested.emit(next);
    if (!this.controlled()) this.value.set(next);
  }
}
