import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { switchMap } from 'rxjs';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { AuthService } from './auth.service';
import { CartService } from './cart.service';
import { NotificationService } from './notification.service';
import { ProductService } from './product.service';

/**
 * "Add to Cart" from product cards. Quantity 1 with no options is only possible when the product
 * has no required customisation; otherwise the customer is sent to the details page to choose.
 */
@Injectable({ providedIn: 'root' })
export class QuickAddService {
  private readonly auth = inject(AuthService);
  private readonly cart = inject(CartService);
  private readonly products = inject(ProductService);
  private readonly notifier = inject(NotificationService);
  private readonly router = inject(Router);

  readonly addingProductId = signal<number | null>(null);

  add(product: { id: number; name: string }): void {
    if (!this.auth.isLoggedIn()) {
      this.notifier.info('Please sign in to add items to your cart.');
      void this.router.navigate(['/login'], { queryParams: { returnUrl: `/shop/${product.id}` } });
      return;
    }
    if (!this.auth.isCustomer()) {
      this.notifier.info('Admin accounts cannot place orders. Use a customer account to shop.');
      return;
    }

    this.addingProductId.set(product.id);
    this.products
      .get(product.id)
      .pipe(
        switchMap((detail) => {
          const needsChoice = detail.customisationGroups.some((g) => g.isRequired && g.options.some((o) => o.isActive));
          if (needsChoice) {
            throw new NeedsOptionsError();
          }
          return this.cart.add({ productId: product.id, quantity: 1 });
        }),
      )
      .subscribe({
        next: () => {
          this.addingProductId.set(null);
          this.notifier.success(`${product.name} added to your cart.`);
        },
        error: (error: unknown) => {
          this.addingProductId.set(null);
          if (error instanceof NeedsOptionsError) {
            this.notifier.info('Please choose your options for this item.');
            void this.router.navigate(['/shop', product.id]);
          } else {
            this.notifier.error(apiErrorMessage(error, 'Could not add this item to your cart.'));
          }
        },
      });
  }
}

class NeedsOptionsError extends Error {}
