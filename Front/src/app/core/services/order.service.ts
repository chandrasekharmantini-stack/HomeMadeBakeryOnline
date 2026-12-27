import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Order, OrderSummary, PagedResult, PaymentMethod } from '../../shared/models/api.models';

/** Customer-facing order endpoints. Admin order endpoints live in AdminService. */
@Injectable({ providedIn: 'root' })
export class OrderService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/orders`;

  place(addressId: number, paymentMethod: PaymentMethod = 'CashOnDelivery'): Observable<Order> {
    return this.http.post<Order>(this.baseUrl, { addressId, paymentMethod });
  }

  list(page = 1, pageSize = 10): Observable<PagedResult<OrderSummary>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<PagedResult<OrderSummary>>(this.baseUrl, { params });
  }

  get(id: number): Observable<Order> {
    return this.http.get<Order>(`${this.baseUrl}/${id}`);
  }
}
