import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../services/auth.service';
import { NotificationService } from '../services/notification.service';

const ANONYMOUS_AUTH_PATHS = ['/api/auth/login', '/api/auth/register', '/api/auth/forgot-password', '/api/auth/reset-password'];

/**
 * Adds the JWT to API requests only, signs the user out when the token has expired or the API
 * answers 401, and reports 403 (the backend remains the authority on permissions).
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const notifier = inject(NotificationService);
  const router = inject(Router);

  const isApi = request.url.startsWith(environment.apiBaseUrl);
  if (!isApi) return next(request);

  const isAnonymousAuthCall = ANONYMOUS_AUTH_PATHS.some((path) => request.url.endsWith(path));
  const token = auth.token;
  const authorised = token && !isAnonymousAuthCall ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

  return next(authorised).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && !isAnonymousAuthCall) {
        if (error.status === 401) {
          auth.handleSessionExpired(router.url);
        } else if (error.status === 403) {
          notifier.error('You do not have permission to do that.');
        }
      }
      return throwError(() => error);
    }),
  );
};
