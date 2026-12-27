import { OrderStatus } from './api.models';

/** Forward progression of an order; `Cancelled` is a terminal side branch. */
export const ORDER_FLOW: readonly OrderStatus[] = [
  'Pending',
  'Confirmed',
  'Preparing',
  'Ready',
  'OutForDelivery',
  'Delivered',
];

export const ALL_ORDER_STATUSES: readonly OrderStatus[] = [...ORDER_FLOW, 'Cancelled'];

export const ORDER_STATUS_LABELS: Record<OrderStatus, string> = {
  Pending: 'Pending',
  Confirmed: 'Confirmed',
  Preparing: 'Preparing',
  Ready: 'Ready',
  OutForDelivery: 'Out for Delivery',
  Delivered: 'Delivered',
  Cancelled: 'Cancelled',
};

export const ORDER_STATUS_ICONS: Record<OrderStatus, string> = {
  Pending: 'hourglass_top',
  Confirmed: 'check_circle',
  Preparing: 'bakery_dining',
  Ready: 'takeout_dining',
  OutForDelivery: 'local_shipping',
  Delivered: 'verified',
  Cancelled: 'cancel',
};
