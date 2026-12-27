import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { CartService } from '../../core/services/cart.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { Cart } from '../../shared/models/api.models';
import { all, click, settle, text } from '../../testing/dom';
import { cart, cartItem } from '../../testing/factories';
import { CartComponent } from './cart.component';

describe('CartComponent', () => {
  let fixture: ComponentFixture<CartComponent>;
  let service: { cart: ReturnType<typeof signal<Cart | null>>; load: jasmine.Spy; updateQuantity: jasmine.Spy; remove: jasmine.Spy; clear: jasmine.Spy };
  let notifier: jasmine.SpyObj<NotificationService>;
  let router: Router;

  async function open(initial: Cart | null) {
    service.load.and.callFake(() => {
      service.cart.set(initial);
      return of(initial);
    });
    fixture = TestBed.createComponent(CartComponent);
    await settle(fixture);
  }

  beforeEach(() => {
    service = {
      cart: signal<Cart | null>(null),
      load: jasmine.createSpy('load'),
      updateQuantity: jasmine.createSpy('updateQuantity'),
      remove: jasmine.createSpy('remove'),
      clear: jasmine.createSpy('clear'),
    };
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    TestBed.configureTestingModule({
      imports: [CartComponent],
      providers: [
        provideRouter([]),
        { provide: CartService, useValue: service },
        { provide: NotificationService, useValue: notifier },
        { provide: ConfirmService, useValue: { confirm: () => of(true) } },
      ],
    });
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
  });

  it('loads the cart from the backend and shows items, customisation and totals', async () => {
    await open(cart());
    expect(service.load).toHaveBeenCalled();
    const content = text(fixture);
    expect(content).toContain('Butter Biscuits');
    expect(content).toContain('Sugar level: Regular Sugar');
    expect(content).toContain('Extra crisp');
    expect(content).toContain('₹150.00 per pack');
    expect(content).toContain('₹300.00');
    expect(content).toContain('Subtotal (2 items)');
    expect(content).toContain('₹40.00');
    expect(content).toContain('₹340.00');
  });

  it('shows free delivery when the charge is zero', async () => {
    await open(cart({ deliveryCharge: 0, totalAmount: 300 }));
    expect(text(fixture)).toContain('Free');
  });

  it('shows an empty state for an empty cart', async () => {
    await open(cart({ items: [], itemCount: 0, subTotal: 0, totalAmount: 0, deliveryCharge: 0 }));
    expect(text(fixture)).toContain('Your cart is empty');
  });

  it('increases and decreases quantity through the API', async () => {
    await open(cart());
    service.updateQuantity.and.returnValue(of(cart()));

    click(fixture, 'button[aria-label="Increase quantity"]');
    expect(service.updateQuantity).toHaveBeenCalledWith(5, 3);

    click(fixture, 'button[aria-label="Decrease quantity"]');
    expect(service.updateQuantity).toHaveBeenCalledWith(5, 1);
  });

  it('does not allow more than the available stock', async () => {
    await open(cart({ items: [cartItem({ quantity: 3, availableQuantity: 3 })] }));
    expect((fixture.nativeElement.querySelector('button[aria-label="Increase quantity"]') as HTMLButtonElement).disabled).toBeTrue();
  });

  it('removes an item', async () => {
    await open(cart());
    service.remove.and.returnValue(of(cart({ items: [], itemCount: 0 })));
    click(fixture, 'button[aria-label="Remove Butter Biscuits"]');
    expect(service.remove).toHaveBeenCalledWith(5);
    expect(notifier.success).toHaveBeenCalled();
  });

  it('clears the cart after confirmation', async () => {
    await open(cart());
    service.clear.and.returnValue(of(cart({ items: [], itemCount: 0 })));
    const clear = all(fixture, 'button').find((b) => b.textContent?.includes('Clear cart'))!;
    clear.click();
    expect(service.clear).toHaveBeenCalled();
  });

  it('blocks checkout and explains when items have issues', async () => {
    await open(cart({ hasIssues: true, items: [cartItem({ isValid: false, issues: ['Only 1 left in stock.'] })] }));
    const content = text(fixture);
    expect(content).toContain('Only 1 left in stock.');
    expect(content).toContain('need your attention');
    const checkout = all(fixture, 'button').find((b) => b.textContent?.includes('Proceed to Checkout')) as HTMLButtonElement;
    expect(checkout.disabled).toBeTrue();
  });

  it('proceeds to checkout', async () => {
    await open(cart());
    (all(fixture, 'button').find((b) => b.textContent?.includes('Proceed to Checkout')) as HTMLButtonElement).click();
    expect(router.navigate).toHaveBeenCalledWith(['/checkout']);
  });
});
