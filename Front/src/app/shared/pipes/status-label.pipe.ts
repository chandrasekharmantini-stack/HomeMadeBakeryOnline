import { Pipe, PipeTransform } from '@angular/core';
import { ORDER_STATUS_LABELS } from '../models/order-status';
import { OrderStatus } from '../models/api.models';

@Pipe({ name: 'statusLabel' })
export class StatusLabelPipe implements PipeTransform {
  transform(status: OrderStatus | string | null | undefined): string {
    return status ? (ORDER_STATUS_LABELS[status as OrderStatus] ?? String(status)) : '';
  }
}
