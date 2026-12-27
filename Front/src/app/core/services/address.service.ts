import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Address, SaveAddressRequest } from '../../shared/models/api.models';

@Injectable({ providedIn: 'root' })
export class AddressService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/addresses`;

  list(): Observable<Address[]> {
    return this.http.get<Address[]>(this.baseUrl);
  }

  get(id: number): Observable<Address> {
    return this.http.get<Address>(`${this.baseUrl}/${id}`);
  }

  create(request: SaveAddressRequest): Observable<Address> {
    return this.http.post<Address>(this.baseUrl, request);
  }

  update(id: number, request: SaveAddressRequest): Observable<Address> {
    return this.http.put<Address>(`${this.baseUrl}/${id}`, request);
  }

  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  setDefault(id: number): Observable<Address> {
    return this.http.put<Address>(`${this.baseUrl}/${id}/default`, null);
  }
}
