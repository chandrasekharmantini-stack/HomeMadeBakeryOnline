import { BreakpointObserver } from '@angular/cdk/layout';
import { Component, computed, inject, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatBadgeModule } from '@angular/material/badge';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatSidenav, MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { map } from 'rxjs';
import { BAKERY } from '../../core/bakery.config';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';

@Component({
  selector: 'app-customer-layout',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatToolbarModule,
    MatSidenavModule,
    MatButtonModule,
    MatIconModule,
    MatBadgeModule,
    MatMenuModule,
    MatDividerModule,
  ],
  template: `
    <mat-sidenav-container class="shell">
      <mat-sidenav #drawer mode="over" position="start" class="drawer" [opened]="false">
        <div class="drawer-brand">
          <img src="logo.svg" alt="" width="40" height="40" />
          <span>{{ bakery.name }}</span>
        </div>
        <nav class="drawer-nav" aria-label="Main">
          @for (link of links; track link.path) {
            <a
              mat-button
              [routerLink]="link.path"
              routerLinkActive="active"
              [routerLinkActiveOptions]="{ exact: link.path === '/' }"
              (click)="drawer.close()"
            >
              {{ link.label }}
            </a>
          }
          <mat-divider />
          @if (auth.isLoggedIn()) {
            @if (auth.isAdmin()) {
              <a mat-button routerLink="/admin" (click)="drawer.close()">Admin dashboard</a>
            } @else {
              <a mat-button routerLink="/orders" (click)="drawer.close()">My Orders</a>
              <a mat-button routerLink="/addresses" (click)="drawer.close()">My Addresses</a>
            }
            <button mat-button type="button" (click)="logout(); drawer.close()">Logout</button>
          } @else {
            <a mat-button routerLink="/login" (click)="drawer.close()">Login</a>
            <a mat-button routerLink="/register" (click)="drawer.close()">Register</a>
          }
        </nav>
      </mat-sidenav>

      <mat-sidenav-content class="content">
        <mat-toolbar class="topbar">
          <div class="container bar">
            @if (isMobile()) {
              <button mat-icon-button type="button" aria-label="Open menu" (click)="drawer.toggle()">
                <mat-icon>menu</mat-icon>
              </button>
            }
            <a class="brand" routerLink="/" aria-label="{{ bakery.name }} home">
              <img src="logo.svg" alt="" width="44" height="44" />
              <span class="brand-text">
                <span class="brand-name">{{ bakery.name }}</span>
                <span class="brand-tag">Baked with love</span>
              </span>
            </a>

            @if (!isMobile()) {
              <nav class="nav" aria-label="Main">
                @for (link of links; track link.path) {
                  <a
                    mat-button
                    [routerLink]="link.path"
                    routerLinkActive="active"
                    [routerLinkActiveOptions]="{ exact: link.path === '/' }"
                  >
                    {{ link.label }}
                  </a>
                }
              </nav>
            }

            <span class="spacer"></span>

            @if (!auth.isAdmin()) {
              <a
                mat-icon-button
                routerLink="/cart"
                aria-label="Shopping cart, {{ cart.itemCount() }} items"
                [matBadge]="cart.itemCount()"
                [matBadgeHidden]="cart.itemCount() === 0"
                matBadgeColor="accent"
                matBadgeSize="small"
              >
                <mat-icon>shopping_cart</mat-icon>
              </a>
            }

            @if (auth.isLoggedIn()) {
              <button mat-button type="button" [matMenuTriggerFor]="userMenu" class="user-btn">
                <mat-icon>account_circle</mat-icon>
                @if (!isMobile()) {
                  <span>{{ firstName() }}</span>
                }
              </button>
              <mat-menu #userMenu="matMenu">
                @if (auth.isAdmin()) {
                  <a mat-menu-item routerLink="/admin"><mat-icon>dashboard</mat-icon>Admin dashboard</a>
                } @else {
                  <a mat-menu-item routerLink="/orders"><mat-icon>receipt_long</mat-icon>My Orders</a>
                  <a mat-menu-item routerLink="/addresses"><mat-icon>location_on</mat-icon>My Addresses</a>
                }
                <a mat-menu-item routerLink="/change-password"><mat-icon>lock_reset</mat-icon>Change password</a>
                <button mat-menu-item type="button" (click)="logout()"><mat-icon>logout</mat-icon>Logout</button>
              </mat-menu>
            } @else if (!isMobile()) {
              <a mat-button routerLink="/login">Login</a>
              <a mat-flat-button routerLink="/register">Register</a>
            }
          </div>
        </mat-toolbar>

        <main id="main"><router-outlet /></main>

        <footer class="footer">
          <div class="container foot-grid">
            <div>
              <div class="brand foot-brand">
                <img src="logo.svg" alt="" width="40" height="40" />
                <span class="brand-name">{{ bakery.name }}</span>
              </div>
              <p>{{ bakery.tagline }}.</p>
            </div>
            <div>
              <h3>Explore</h3>
              @for (link of links; track link.path) {
                <a [routerLink]="link.path">{{ link.label }}</a>
              }
            </div>
            <div>
              <h3>Get in touch</h3>
              <p>{{ bakery.phone }}</p>
              <p>{{ bakery.email }}</p>
              <p>{{ bakery.hours }}</p>
            </div>
          </div>
          <div class="copy">© {{ year }} {{ bakery.name }}. Made fresh, made with love.</div>
        </footer>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    .shell {
      min-height: 100vh;
      background: transparent;
    }
    .drawer {
      width: 270px;
      background: var(--bk-cream);
    }
    .drawer-brand {
      display: flex;
      align-items: center;
      gap: 0.6rem;
      padding: 1rem;
      font-family: 'Playfair Display', serif;
      font-weight: 600;
      color: var(--bk-choc);
    }
    .drawer-nav {
      display: flex;
      flex-direction: column;
      align-items: stretch;
      padding: 0.5rem;
      a,
      button {
        justify-content: flex-start;
      }
    }
    .content {
      display: flex;
      flex-direction: column;
      min-height: 100vh;
    }
    main {
      flex: 1;
    }
    .topbar {
      position: sticky;
      top: 0;
      z-index: 20;
      height: 72px;
      padding: 0;
      background: rgba(255, 250, 241, 0.96);
      backdrop-filter: blur(6px);
      border-bottom: 1px solid var(--bk-border);
      color: var(--bk-choc);
    }
    .bar {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    .brand {
      display: inline-flex;
      align-items: center;
      gap: 0.6rem;
      color: var(--bk-choc);
      text-decoration: none;
    }
    .brand-text {
      display: flex;
      flex-direction: column;
      line-height: 1.1;
    }
    .brand-name {
      font-family: 'Playfair Display', Georgia, serif;
      font-weight: 700;
      font-size: 1.25rem;
    }
    .brand-tag {
      font-size: 0.68rem;
      letter-spacing: 0.14em;
      text-transform: uppercase;
      color: var(--bk-caramel);
    }
    .nav {
      display: flex;
      gap: 0.1rem;
      margin-left: 1.5rem;
    }
    .nav a.active,
    .drawer-nav a.active {
      color: var(--bk-caramel);
      font-weight: 600;
    }
    .user-btn mat-icon {
      margin-right: 0.25rem;
    }
    @media (max-width: 480px) {
      .brand-tag {
        display: none;
      }
    }
    .footer {
      margin-top: 3rem;
      background: var(--bk-choc-dark);
      color: #f1dcc2;
      padding: 2.5rem 0 1rem;
      h3 {
        color: #fffaf1;
        font-size: 1rem;
      }
      a {
        display: block;
        color: #f1dcc2;
        margin-bottom: 0.3rem;
      }
      p {
        margin: 0 0 0.3rem;
        font-size: 0.9rem;
      }
    }
    .foot-brand {
      color: #fffaf1;
      margin-bottom: 0.5rem;
    }
    .foot-grid {
      display: grid;
      grid-template-columns: 2fr 1fr 1.5fr;
      gap: 2rem;
      @media (max-width: 720px) {
        grid-template-columns: 1fr;
      }
    }
    .copy {
      text-align: center;
      font-size: 0.8rem;
      margin-top: 2rem;
      padding-top: 1rem;
      border-top: 1px solid rgba(241, 220, 194, 0.2);
    }
  `,
})
export class CustomerLayoutComponent {
  protected readonly auth = inject(AuthService);
  protected readonly cart = inject(CartService);
  private readonly router = inject(Router);
  private readonly breakpoints = inject(BreakpointObserver);
  private readonly drawer = viewChild<MatSidenav>('drawer');

  protected readonly bakery = BAKERY;
  protected readonly year = new Date().getFullYear();
  protected readonly links = [
    { path: '/', label: 'Home' },
    { path: '/shop', label: 'Shop' },
    { path: '/about', label: 'About Us' },
    { path: '/contact', label: 'Contact Us' },
  ];

  protected readonly isMobile = toSignal(
    this.breakpoints.observe('(max-width: 899.98px)').pipe(map((state) => state.matches)),
    { initialValue: false },
  );
  protected readonly firstName = computed(() => this.auth.user()?.fullName.split(' ')[0] ?? '');

  protected logout(): void {
    this.drawer()?.close();
    this.auth.logout();
  }
}
