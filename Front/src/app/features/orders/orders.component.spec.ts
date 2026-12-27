import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { OrderService } from '../../core/services/order.service';
import { all, settle, text } from '../../testing/dom';
import { order, orderSummary, paged } from '../../testing/factories';
import { OrderDetailComponent } from './order-detail.component';
import { OrdersComponent } from './orders.component';

describe('OrdersComponent (order history)', () => {
  let fixture: ComponentFixture<OrdersComponent>;
  let service: jasmine.SpyObj<OrderService>;

  beforeEach(() => {
    service = jasmine.createSpyObj('OrderService', ['list', 'get']);
    TestBed.configureTestingModule({
      imports: [OrdersComponent],
      providers: [provideRouter([]), { provide: OrderService, useValue: service }],
    });
  });

  it('lists orders with number, date, products, quantity, total and status', async () => {
    service.list.and.returnValue(of(paged([orderSummary({ id: 7, orderStatus: 'OutForDelivery' })], 1, 10)));
    service.get.and.returnValue(of(order({ id: 7 })));
    fixture = TestBed.createComponent(OrdersComponent);
    await settle(fixture);

    const content = text(fixture);
    expect(content).toContain('HMB-20260101-ABC123');
    expect(content).toContain('Jan 1, 2026');
    expect(content).toContain('Butter Biscuits × 2');
    expect(content).toContain('₹340.00');
    expect(content).toContain('Out for Delivery');
    expect(fixture.nativeElement.querySelector('a[href="/orders/7"]')).toBeTruthy();
  });

  it('falls back to the item count if order details cannot be loaded', async () => {
    service.list.and.returnValue(of(paged([orderSummary({ itemCount: 3 })], 1, 10)));
    service.get.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    fixture = TestBed.createComponent(OrdersComponent);
    await settle(fixture);
    expect(text(fixture)).toContain('3 items');
  });

  it('shows an empty state when the customer has no orders', async () => {
    service.list.and.returnValue(of(paged([], 1, 10)));
    fixture = TestBed.createComponent(OrdersComponent);
    await settle(fixture);
    expect(text(fixture)).toContain('No orders yet');
  });

  it('requests the next page', async () => {
    service.list.and.returnValue(of(paged([orderSummary()], 1, 10, 25)));
    service.get.and.returnValue(of(order()));
    fixture = TestBed.createComponent(OrdersComponent);
    await settle(fixture);

    (fixture.nativeElement.querySelector('button.mat-mdc-paginator-navigation-next') as HTMLButtonElement).click();
    await settle(fixture);
    expect(service.list).toHaveBeenCalledWith(2, 10);
  });

  it('shows an error state with retry', async () => {
    service.list.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    fixture = TestBed.createComponent(OrdersComponent);
    await settle(fixture);
    expect(all(fixture, '[role="alert"]').length).toBe(1);
  });
});

describe('OrderDetailComponent', () => {
  let service: jasmine.SpyObj<OrderService>;

  beforeEach(() => {
    service = jasmine.createSpyObj('OrderService', ['get']);
    TestBed.configureTestingModule({
      imports: [OrderDetailComponent],
      providers: [provideRouter([]), { provide: OrderService, useValue: service }],
    });
  });

  async function open(id: string, placed?: string) {
    const fixture = TestBed.createComponent(OrderDetailComponent);
    fixture.componentRef.setInput('id', id);
    fixture.componentRef.setInput('placed', placed);
    await settle(fixture);
    return fixture;
  }

  it('shows order items, customisation, address, totals and the status timeline', async () => {
    service.get.and.returnValue(of(order({ orderStatus: 'Preparing' })));
    const fixture = await open('7');
    const content = text(fixture);
    expect(content).toContain('HMB-20260101-ABC123');
    expect(content).toContain('Sugar level: Less Sugar');
    expect(content).toContain('Extra crisp');
    expect(content).toContain('12 MG Road');
    expect(content).toContain('₹340.00');
    for (const status of ['Pending', 'Confirmed', 'Preparing', 'Ready', 'Out for Delivery', 'Delivered']) {
      expect(content).withContext(status).toContain(status);
    }
    expect(content).not.toContain('Thank you');
  });

  it('shows a success message with the order number right after placing', async () => {
    service.get.and.returnValue(of(order()));
    const fixture = await open('7', '1');
    expect(text(fixture)).toContain('Your order has been placed');
    expect(text(fixture)).toContain('HMB-20260101-ABC123');
  });

  it('shows cancelled orders clearly', async () => {
    service.get.and.returnValue(of(order({ orderStatus: 'Cancelled', allowedNextStatuses: [] })));
    const fixture = await open('7');
    expect(text(fixture)).toContain('This order was cancelled.');
  });

  it('shows not-found for another customer\'s or unknown order', async () => {
    service.get.and.returnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
    const fixture = await open('99');
    expect(text(fixture)).toContain('Order not found');
  });
});
