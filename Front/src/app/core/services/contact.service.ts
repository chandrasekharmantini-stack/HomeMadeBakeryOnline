import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CustomerEnquiryRequest, MessageResponse } from '../../shared/models/api.models';

@Injectable({ providedIn: 'root' })
export class ContactService {
  private readonly http = inject(HttpClient);
  private readonly endpoint = `${environment.apiBaseUrl}/api/contact/enquiries`;

  submit(request: CustomerEnquiryRequest): Observable<MessageResponse> {
    return this.http.post<MessageResponse>(this.endpoint, request);
  }
}
