import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AdminOrderQuery,
  CreateCustomisationGroupRequest,
  CustomisationGroup,
  Dashboard,
  Order,
  OrderStatus,
  OrderSummary,
  OptionInput,
  PagedResult,
  Product,
  ProductListItem,
  SaveProductRequest,
  UpdateCustomisationGroupRequest,
  UpdateCustomisationOptionRequest,
  UpdateStockRequest,
} from '../../shared/models/api.models';

/** Admin-only operations. The API enforces the Admin role; the UI only hides what it cannot use. */
@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);
  private readonly api = `${environment.apiBaseUrl}/api`;

  // ---------- Dashboard & orders ----------
  dashboard(): Observable<Dashboard> {
    return this.http.get<Dashboard>(`${this.api}/admin/dashboard`);
  }

  orders(query: AdminOrderQuery = {}): Observable<PagedResult<OrderSummary>> {
    let params = new HttpParams().set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 10);
    if (query.status) params = params.set('status', query.status);
    if (query.search?.trim()) params = params.set('search', query.search.trim());
    return this.http.get<PagedResult<OrderSummary>>(`${this.api}/admin/orders`, { params });
  }

  order(id: number): Observable<Order> {
    return this.http.get<Order>(`${this.api}/admin/orders/${id}`);
  }

  updateOrderStatus(id: number, status: OrderStatus): Observable<Order> {
    return this.http.patch<Order>(`${this.api}/admin/orders/${id}/status`, { status });
  }

  // ---------- Products ----------
  /** Admin listing includes unavailable products (the API decides by the caller's role). */
  products(search: string | null, categoryId: number | null, page: number, pageSize: number): Observable<PagedResult<ProductListItem>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (categoryId) params = params.set('categoryId', categoryId);
    if (search?.trim()) params = params.set('search', search.trim());
    return this.http.get<PagedResult<ProductListItem>>(`${this.api}/products`, { params });
  }

  createProduct(request: SaveProductRequest): Observable<Product> {
    return this.http.post<Product>(`${this.api}/products`, request);
  }

  updateProduct(id: number, request: SaveProductRequest): Observable<Product> {
    return this.http.put<Product>(`${this.api}/products/${id}`, request);
  }

  /** Soft delete – order history keeps its snapshot. */
  deleteProduct(id: number): Observable<void> {
    return this.http.delete<void>(`${this.api}/products/${id}`);
  }

  updateStock(id: number, request: UpdateStockRequest): Observable<Product> {
    return this.http.patch<Product>(`${this.api}/products/${id}/stock`, request);
  }

  uploadImage(productId: number, file: File, isPrimary: boolean): Observable<Product> {
    const form = new FormData();
    form.append('file', file, file.name);
    if (isPrimary) form.append('isPrimary', 'true');
    return this.http.post<Product>(`${this.api}/products/${productId}/images`, form);
  }

  deleteImage(productId: number, imageId: number): Observable<void> {
    return this.http.delete<void>(`${this.api}/products/${productId}/images/${imageId}`);
  }

  // ---------- Customisation ----------
  createGroup(productId: number, request: CreateCustomisationGroupRequest): Observable<CustomisationGroup> {
    return this.http.post<CustomisationGroup>(`${this.api}/products/${productId}/customisation-groups`, request);
  }

  updateGroup(productId: number, groupId: number, request: UpdateCustomisationGroupRequest): Observable<CustomisationGroup> {
    return this.http.put<CustomisationGroup>(`${this.api}/products/${productId}/customisation-groups/${groupId}`, request);
  }

  deleteGroup(productId: number, groupId: number): Observable<void> {
    return this.http.delete<void>(`${this.api}/products/${productId}/customisation-groups/${groupId}`);
  }

  createOption(productId: number, groupId: number, request: OptionInput): Observable<CustomisationGroup> {
    return this.http.post<CustomisationGroup>(
      `${this.api}/products/${productId}/customisation-groups/${groupId}/options`,
      request,
    );
  }

  updateOption(
    productId: number,
    groupId: number,
    optionId: number,
    request: UpdateCustomisationOptionRequest,
  ): Observable<CustomisationGroup> {
    return this.http.put<CustomisationGroup>(
      `${this.api}/products/${productId}/customisation-groups/${groupId}/options/${optionId}`,
      request,
    );
  }

  deleteOption(productId: number, groupId: number, optionId: number): Observable<void> {
    return this.http.delete<void>(`${this.api}/products/${productId}/customisation-groups/${groupId}/options/${optionId}`);
  }
}
