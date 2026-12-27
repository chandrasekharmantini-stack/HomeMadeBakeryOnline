import { Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { OrderStatus } from '../models/api.models';
import { ORDER_STATUS_ICONS, ORDER_STATUS_LABELS } from '../models/order-status';

@Component({
  selector: 'app-status-chip',
  imports: [MatIconModule],
  template: `<span class="status-chip s-{{ status() }}">
    <mat-icon aria-hidden="true">{{ icon() }}</mat-icon>{{ label() }}
  </span>`,
})
export class StatusChipComponent {
  readonly status = input.required<OrderStatus>();

  protected icon(): string {
    return ORDER_STATUS_ICONS[this.status()] ?? 'help';
  }

  protected label(): string {
    return ORDER_STATUS_LABELS[this.status()] ?? this.status();
  }
}
