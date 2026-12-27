import { BreakpointObserver } from '@angular/cdk/layout';
import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { map } from 'rxjs';
import { BAKERY } from '../../core/bakery.config';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-admin-layout',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatSidenavModule,
    MatToolbarModule,
    MatListModule,
    MatIconModule,
    MatButtonModule,
  ],
  template: `
    <mat-sidenav-container class="admin-shell">
      <mat-sidenav
        #nav
        class="admin-nav"
        [mode]="isMobile() ? 'over' : 'side'"
        [opened]="!isMobile()"
        [fixedInViewport]="true"
      >
        <div class="admin-brand">
          <img src="logo.svg" alt="" width="40" height="40" />
          <div>
            <strong>{{ bakery.name }}</strong>
            <small>Admin console</small>
          </div>
        </div>
        <mat-nav-list aria-label="Admin">
          @for (item of items; track item.path) {
            <a
              mat-list-item
              [routerLink]="item.path"
              routerLinkActive="active"
              [routerLinkActiveOptions]="{ exact: item.exact }"
              (click)="isMobile() && nav.close()"
            >
              <mat-icon matListItemIcon>{{ item.icon }}</mat-icon>
              <span matListItemTitle>{{ item.label }}</span>
            </a>
          }
        </mat-nav-list>
        <div class="nav-foot">
          <a mat-list-item routerLink="/shop" class="plain"><mat-icon matListItemIcon>storefront</mat-icon><span matListItemTitle>View storefront</span></a>
        </div>
      </mat-sidenav>

      <mat-sidenav-content>
        <mat-toolbar class="admin-top">
          @if (isMobile()) {
            <button mat-icon-button type="button" aria-label="Open menu" (click)="nav.toggle()"><mat-icon>menu</mat-icon></button>
          }
          <span class="title">Bakery administration</span>
          <span class="spacer"></span>
          <span class="who"><mat-icon>admin_panel_settings</mat-icon>{{ auth.user()?.fullName }}</span>
          <button mat-stroked-button type="button" (click)="auth.logout()"><mat-icon>logout</mat-icon>Logout</button>
        </mat-toolbar>
        <main class="admin-main"><router-outlet /></main>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    .admin-shell {
      min-height: 100vh;
      background: #fbf3e4;
    }
    .admin-nav {
      width: 250px;
      background: var(--bk-choc-dark);
      color: #f1dcc2;
      border-radius: 0;
      --mat-list-list-item-label-text-color: #f1dcc2;
      --mat-list-list-item-leading-icon-color: #f1dcc2;
      --mat-list-list-item-hover-label-text-color: #fff;
      --mat-list-list-item-focus-label-text-color: #fff;
    }
    .admin-brand {
      display: flex;
      align-items: center;
      gap: 0.7rem;
      padding: 1.2rem 1rem;
      color: #fffaf1;
      small {
        display: block;
        color: #d9b999;
        letter-spacing: 0.1em;
        text-transform: uppercase;
        font-size: 0.65rem;
      }
    }
    a.active {
      background: rgba(255, 250, 241, 0.14);
    }
    .nav-foot {
      position: absolute;
      bottom: 0;
      width: 100%;
      padding: 0.5rem 0;
      border-top: 1px solid rgba(241, 220, 194, 0.2);
    }
    .admin-top {
      position: sticky;
      top: 0;
      z-index: 10;
      background: #fffaf1;
      border-bottom: 1px solid var(--bk-border);
      color: var(--bk-choc);
      gap: 0.75rem;
    }
    .title {
      font-family: 'Playfair Display', serif;
      font-weight: 600;
    }
    .who {
      display: inline-flex;
      gap: 0.3rem;
      align-items: center;
      font-size: 0.9rem;
      @media (max-width: 640px) {
        display: none;
      }
    }
    .admin-main {
      padding: 1.5rem;
      max-width: 1300px;
      margin: 0 auto;
      @media (max-width: 640px) {
        padding: 1rem;
      }
    }
  `,
})
export class AdminLayoutComponent {
  protected readonly auth = inject(AuthService);
  private readonly breakpoints = inject(BreakpointObserver);
  protected readonly bakery = BAKERY;

  protected readonly isMobile = toSignal(
    this.breakpoints.observe('(max-width: 959.98px)').pipe(map((s) => s.matches)),
    { initialValue: false },
  );

  protected readonly items = [
    { path: '/admin', label: 'Dashboard', icon: 'dashboard', exact: true },
    { path: '/admin/products', label: 'Products', icon: 'inventory_2', exact: false },
    { path: '/admin/orders', label: 'Orders', icon: 'receipt_long', exact: false },
  ];
}
