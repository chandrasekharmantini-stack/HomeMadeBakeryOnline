import { HttpClient } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, catchError, of, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AddCartItemRequest, Cart } from '../../shared/models/api.models';
import { AuthService } from './auth.service';

@Injectable({ providedIn: 'root' })
export class CartService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/cart`;

  private readonly _cart = signal<Cart | null>(null);
  readonly cart = this._cart.asReadonly();
  readonly itemCount = computed(() => this._cart()?.itemCount ?? 0);

  constructor() {
    // Keep the cart badge in sync with the signed-in customer; guests and admins have no cart.
    effect(() => {
      const isCustomer = this.auth.isLoggedIn() && this.auth.isCustomer();
      untracked(() => {
        if (isCustomer) {
          this.load().pipe(catchError(() => of(null))).subscribe();
        } else {
          this._cart.set(null);
        }
      });
    });
  }

  load(): Observable<Cart> {
    return this.http.get<Cart>(this.baseUrl).pipe(tap((cart) => this._cart.set(cart)));
  }

  add(request: AddCartItemRequest): Observable<Cart> {
    return this.http.post<Cart>(`${this.baseUrl}/items`, request).pipe(tap((cart) => this._cart.set(cart)));
  }

  updateQuantity(itemId: number, quantity: number): Observable<Cart> {
    return this.http.put<Cart>(`${this.baseUrl}/items/${itemId}`, { quantity }).pipe(tap((cart) => this._cart.set(cart)));
  }

  remove(itemId: number): Observable<Cart> {
    return this.http.delete<Cart>(`${this.baseUrl}/items/${itemId}`).pipe(tap((cart) => this._cart.set(cart)));
  }

  clear(): Observable<Cart> {
    return this.http.delete<Cart>(this.baseUrl).pipe(tap((cart) => this._cart.set(cart)));
  }

  /** Local reset after the server emptied the cart (e.g. order placed). */
  reset(): void {
    this._cart.set(null);
  }
}
