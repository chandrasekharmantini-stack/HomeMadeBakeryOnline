import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, expand, map, reduce, EMPTY } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Category, PagedResult, Product, ProductListItem, ProductQuery } from '../../shared/models/api.models';

/** Public, read-only product endpoints. Admin mutations live in AdminService. */
@Injectable({ providedIn: 'root' })
export class ProductService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/api`;

  categories(): Observable<Category[]> {
    return this.http.get<Category[]>(`${this.baseUrl}/categories`);
  }

  list(query: ProductQuery = {}): Observable<PagedResult<ProductListItem>> {
    let params = new HttpParams().set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 20);
    if (query.categoryId) params = params.set('categoryId', query.categoryId);
    if (query.search?.trim()) params = params.set('search', query.search.trim());
    return this.http.get<PagedResult<ProductListItem>>(`${this.baseUrl}/products`, { params });
  }

  /** Fetches every page (API max page size is 100) so the shop can sort and paginate consistently. */
  listAll(query: Omit<ProductQuery, 'page' | 'pageSize'> = {}): Observable<ProductListItem[]> {
    return this.list({ ...query, page: 1, pageSize: 100 }).pipe(
      expand((result) => (result.page < result.totalPages ? this.list({ ...query, page: result.page + 1, pageSize: 100 }) : EMPTY)),
      reduce((all, result) => all.concat(result.items), [] as ProductListItem[]),
    );
  }

  get(id: number): Observable<Product> {
    return this.http.get<Product>(`${this.baseUrl}/products/${id}`);
  }

  /** Newest-first helper used by home page sections. */
  latest(count: number, categoryId?: number): Observable<ProductListItem[]> {
    return this.list({ categoryId, page: 1, pageSize: count }).pipe(map((r) => r.items));
  }
}
