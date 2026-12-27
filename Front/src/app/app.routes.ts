import { Routes } from '@angular/router';
import { adminGuard, authGuard, customerGuard, guestGuard } from './core/guards/auth.guards';

const TITLE = 'Homemade Bakery';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./features/layout/customer-layout.component').then((m) => m.CustomerLayoutComponent),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: `${TITLE} – Fresh biscuits & cakes`,
        loadComponent: () => import('./features/home/home.component').then((m) => m.HomeComponent),
      },
      {
        path: 'shop',
        title: `Shop – ${TITLE}`,
        loadComponent: () => import('./features/products/shop.component').then((m) => m.ShopComponent),
      },
      {
        path: 'shop/:id',
        title: `Product – ${TITLE}`,
        loadComponent: () => import('./features/products/product-detail.component').then((m) => m.ProductDetailComponent),
      },
      {
        path: 'about',
        title: `About Us – ${TITLE}`,
        loadComponent: () => import('./features/home/about.component').then((m) => m.AboutComponent),
      },
      {
        path: 'contact',
        title: `Contact Us – ${TITLE}`,
        loadComponent: () => import('./features/home/contact.component').then((m) => m.ContactComponent),
      },
      {
        path: 'login',
        canActivate: [guestGuard],
        title: `Sign in – ${TITLE}`,
        loadComponent: () => import('./features/auth/login.component').then((m) => m.LoginComponent),
      },
      {
        path: 'register',
        canActivate: [guestGuard],
        title: `Create account – ${TITLE}`,
        loadComponent: () => import('./features/auth/register.component').then((m) => m.RegisterComponent),
      },
      {
        path: 'forgot-password',
        title: `Forgot password – ${TITLE}`,
        loadComponent: () => import('./features/auth/forgot-password.component').then((m) => m.ForgotPasswordComponent),
      },
      {
        path: 'reset-password',
        title: `Reset password – ${TITLE}`,
        loadComponent: () => import('./features/auth/reset-password.component').then((m) => m.ResetPasswordComponent),
      },
      {
        path: 'change-password',
        canActivate: [authGuard],
        title: `Change password – ${TITLE}`,
        loadComponent: () => import('./features/auth/change-password.component').then((m) => m.ChangePasswordComponent),
      },
      {
        path: 'cart',
        canActivate: [customerGuard],
        title: `Your cart – ${TITLE}`,
        loadComponent: () => import('./features/cart/cart.component').then((m) => m.CartComponent),
      },
      {
        path: 'checkout',
        canActivate: [customerGuard],
        title: `Checkout – ${TITLE}`,
        loadComponent: () => import('./features/checkout/checkout.component').then((m) => m.CheckoutComponent),
      },
      {
        path: 'addresses',
        canActivate: [customerGuard],
        title: `My addresses – ${TITLE}`,
        loadComponent: () => import('./features/addresses/addresses.component').then((m) => m.AddressesComponent),
      },
      {
        path: 'orders',
        canActivate: [customerGuard],
        title: `My orders – ${TITLE}`,
        loadComponent: () => import('./features/orders/orders.component').then((m) => m.OrdersComponent),
      },
      {
        path: 'orders/:id',
        canActivate: [customerGuard],
        title: `Order details – ${TITLE}`,
        loadComponent: () => import('./features/orders/order-detail.component').then((m) => m.OrderDetailComponent),
      },
    ],
  },
  {
    path: 'admin',
    canActivate: [adminGuard],
    canActivateChild: [adminGuard],
    loadComponent: () => import('./features/layout/admin-layout.component').then((m) => m.AdminLayoutComponent),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: `Dashboard – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/dashboard.component').then((m) => m.DashboardComponent),
      },
      {
        path: 'products',
        title: `Products – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/admin-products.component').then((m) => m.AdminProductsComponent),
      },
      {
        path: 'products/new',
        title: `New product – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/product-form.component').then((m) => m.ProductFormComponent),
      },
      {
        path: 'products/:id',
        title: `Product – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/admin-product-view.component').then((m) => m.AdminProductViewComponent),
      },
      {
        path: 'products/:id/edit',
        title: `Edit product – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/product-form.component').then((m) => m.ProductFormComponent),
      },
      {
        path: 'orders',
        title: `Orders – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/admin-orders.component').then((m) => m.AdminOrdersComponent),
      },
      {
        path: 'orders/:id',
        title: `Order – ${TITLE} Admin`,
        loadComponent: () => import('./features/admin/admin-order-detail.component').then((m) => m.AdminOrderDetailComponent),
      },
    ],
  },
  {
    path: '**',
    title: `Page not found – ${TITLE}`,
    loadComponent: () => import('./features/layout/not-found.component').then((m) => m.NotFoundComponent),
  },
];
