import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AddressService } from '../../core/services/address.service';
import { CartService } from '../../core/services/cart.service';
import { NotificationService } from '../../core/services/notification.service';
import { OrderService } from '../../core/services/order.service';
import { all, settle, text } from '../../testing/dom';
import { address, cart, cartItem, order } from '../../testing/factories';
import { CheckoutComponent } from './checkout.component';

describe('CheckoutComponent', () => {
  let fixture: ComponentFixture<CheckoutComponent>;
  let cartService: jasmine.SpyObj<CartService>;
  let addresses: jasmine.SpyObj<AddressService>;
  let orders: jasmine.SpyObj<OrderService>;
  let notifier: jasmine.SpyObj<NotificationService>;
  let router: Router;

  const saved = [address({ id: 1, isDefault: false }), address({ id: 2, addressLine1: '5 Park Street', city: 'Mysuru', pincode: '570001', isDefault: true })];

  async function open(c = cart(), list = saved) {
    cartService.load.and.returnValue(of(c));
    addresses.list.and.returnValue(of(list));
    fixture = TestBed.createComponent(CheckoutComponent);
    await settle(fixture);
  }

  const placeButton = () => all(fixture, 'button.place')[0] as HTMLButtonElement;

  beforeEach(() => {
    cartService = jasmine.createSpyObj('CartService', ['load', 'reset']);
    addresses = jasmine.createSpyObj('AddressService', ['list']);
    orders = jasmine.createSpyObj('OrderService', ['place']);
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    TestBed.configureTestingModule({
      imports: [CheckoutComponent],
      providers: [
        provideRouter([]),
        { provide: CartService, useValue: cartService },
        { provide: AddressService, useValue: addresses },
        { provide: OrderService, useValue: orders },
        { provide: NotificationService, useValue: notifier },
      ],
    });
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
  });

  it('shows products, quantities, customisation, instructions, address choices and totals', async () => {
    await open();
    const content = text(fixture);
    expect(content).toContain('Butter Biscuits');
    expect(content).toContain('2 × ₹150.00');
    expect(content).toContain('Sugar level: Regular Sugar');
    expect(content).toContain('Extra crisp');
    expect(content).toContain('12 MG Road');
    expect(content).toContain('5 Park Street');
    expect(content).toContain('₹300.00');
    expect(content).toContain('₹40.00');
    expect(content).toContain('₹340.00');
    expect(content).toContain('Cash on delivery');
  });

  it('preselects the default address', async () => {
    await open();
    expect(text(fixture)).toContain('Delivering to Mysuru – 570001');
  });

  it('places the order for the selected address and navigates to its details', async () => {
    orders.place.and.returnValue(of(order({ id: 42, orderNumber: 'HMB-20260101-ZZZ999' })));
    await open();

    placeButton().click();
    await settle(fixture);

    expect(orders.place).toHaveBeenCalledWith(2, 'CashOnDelivery');
    expect(cartService.reset).toHaveBeenCalled();
    expect(notifier.success).toHaveBeenCalledWith(jasmine.stringContaining('HMB-20260101-ZZZ999'));
    expect(router.navigate).toHaveBeenCalledWith(['/orders', 42], { queryParams: { placed: 1 } });
  });

  it('lets the customer choose a different saved address', async () => {
    orders.place.and.returnValue(of(order()));
    await open();
    const first = all(fixture, 'mat-radio-button input')[0] as HTMLInputElement;
    first.click();
    await settle(fixture);
    placeButton().click();
    await settle(fixture);
    expect(orders.place).toHaveBeenCalledWith(1, 'CashOnDelivery');
  });

  it('asks for an address when none are saved and blocks ordering', async () => {
    await open(cart(), []);
    expect(text(fixture)).toContain('New delivery address');
    expect(placeButton().disabled).toBeTrue();
    expect(orders.place).not.toHaveBeenCalled();
  });

  it('refuses to order when cart items have issues', async () => {
    await open(cart({ hasIssues: true, items: [cartItem({ isValid: false, issues: ['Out of stock'] })] }));
    expect(placeButton().disabled).toBeTrue();
    expect(text(fixture)).toContain('need attention');
  });

  it('shows the backend error (e.g. insufficient stock) and refreshes the cart', async () => {
    orders.place.and.returnValue(
      throwError(() => new HttpErrorResponse({ status: 409, error: { detail: 'Insufficient stock for Butter Biscuits.' } })),
    );
    await open();
    placeButton().click();
    await settle(fixture);

    expect(text(fixture)).toContain('Insufficient stock for Butter Biscuits.');
    expect(router.navigate).not.toHaveBeenCalled();
    expect(cartService.load).toHaveBeenCalledTimes(2);
  });

  it('shows an empty state for an empty cart', async () => {
    await open(cart({ items: [], itemCount: 0 }));
    expect(text(fixture)).toContain('Your cart is empty');
  });
});
