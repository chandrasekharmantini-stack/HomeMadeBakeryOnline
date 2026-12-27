import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, of, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AuthResponse,
  ChangePasswordRequest,
  LoginRequest,
  MessageResponse,
  Profile,
  RegisterRequest,
  ResetPasswordRequest,
  Role,
} from '../../shared/models/api.models';
import { NotificationService } from './notification.service';

export interface Session {
  accessToken: string;
  expiresAtUtc: string;
  user: Profile;
}

export const SESSION_STORAGE_KEY = 'bakery.session';

/** setTimeout cannot exceed a signed 32-bit integer of milliseconds. */
const MAX_TIMER_MS = 2_147_483_647;

export function parseUtc(value: string): number {
  const hasZone = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(value);
  return Date.parse(hasZone ? value : `${value}Z`);
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly notifier = inject(NotificationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/auth`;

  private expiryTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly _session = signal<Session | null>(null);

  readonly user = computed(() => this._session()?.user ?? null);
  readonly isLoggedIn = computed(() => this._session() !== null);
  readonly isAdmin = computed(() => this.user()?.roles.includes('Admin') ?? false);
  readonly isCustomer = computed(() => this.user()?.roles.includes('Customer') ?? false);

  constructor() {
    this.restore();
    if (typeof window !== 'undefined') {
      window.addEventListener('storage', (event) => {
        if (event.key === SESSION_STORAGE_KEY) this.restore();
      });
    }
  }

  get token(): string | null {
    const session = this._session();
    if (!session) return null;
    if (this.isExpired(session)) {
      this.clearSession();
      return null;
    }
    return session.accessToken;
  }

  hasRole(role: Role): boolean {
    return this.token !== null && (this.user()?.roles.includes(role) ?? false);
  }

  /** Where a signed-in user belongs after login. */
  homeUrl(): string {
    return this.isAdmin() ? '/admin' : '/';
  }

  register(request: RegisterRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/register`, request).pipe(tap((r) => this.setSession(r)));
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/login`, request).pipe(tap((r) => this.setSession(r)));
  }

  forgotPassword(email: string): Observable<MessageResponse> {
    return this.http.post<MessageResponse>(`${this.baseUrl}/forgot-password`, { email });
  }

  resetPassword(request: ResetPasswordRequest): Observable<MessageResponse> {
    return this.http.post<MessageResponse>(`${this.baseUrl}/reset-password`, request);
  }

  /** Returns a fresh token; the previous one is invalidated by the API. */
  changePassword(request: ChangePasswordRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/change-password`, request).pipe(tap((r) => this.setSession(r)));
  }

  readonly mustChangePassword = computed(() => this.user()?.mustChangePassword === true);

  /** Revokes the token on the server (best effort) and clears the local session. */
  logout(): void {
    if (this.token) {
      this.http
        .post<void>(`${this.baseUrl}/logout`, null)
        .pipe(catchError(() => of(null)))
        .subscribe();
    }
    this.clearSession();
    void this.router.navigate(['/']);
  }

  /** Called when the token expired locally or the API rejected it with 401. */
  handleSessionExpired(returnUrl?: string): void {
    const hadSession = this._session() !== null;
    this.clearSession();
    this.notifier.info(hadSession ? 'Your session has expired. Please sign in again.' : 'Please sign in to continue.');
    void this.router.navigate(['/login'], { queryParams: { returnUrl: returnUrl ?? this.router.url } });
  }

  private setSession(response: AuthResponse): void {
    const session: Session = {
      accessToken: response.accessToken,
      expiresAtUtc: response.expiresAtUtc,
      user: response.user,
    };
    localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session));
    this.applySession(session);
  }

  private restore(): void {
    try {
      const raw = localStorage.getItem(SESSION_STORAGE_KEY);
      const session = raw ? (JSON.parse(raw) as Session) : null;
      if (session && session.accessToken && !this.isExpired(session)) {
        this.applySession(session);
        return;
      }
    } catch {
      // corrupt storage falls through to a clean logged-out state
    }
    this.clearSession();
  }

  private applySession(session: Session): void {
    this._session.set(session);
    this.scheduleExpiry(session);
  }

  private clearSession(): void {
    if (this.expiryTimer) clearTimeout(this.expiryTimer);
    this.expiryTimer = null;
    localStorage.removeItem(SESSION_STORAGE_KEY);
    this._session.set(null);
  }

  private isExpired(session: Session): boolean {
    const expires = parseUtc(session.expiresAtUtc);
    return Number.isNaN(expires) || expires <= Date.now();
  }

  private scheduleExpiry(session: Session): void {
    if (this.expiryTimer) clearTimeout(this.expiryTimer);
    const remaining = parseUtc(session.expiresAtUtc) - Date.now();
    this.expiryTimer = setTimeout(() => this.handleSessionExpired(), Math.min(Math.max(remaining, 0), MAX_TIMER_MS));
  }
}
