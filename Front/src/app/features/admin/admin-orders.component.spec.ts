import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of, throwError } from 'rxjs';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { all, settle, text } from '../../testing/dom';
import { order, orderSummary, paged } from '../../testing/factories';
import { AdminOrderDetailComponent } from './admin-order-detail.component';
import { AdminOrdersComponent } from './admin-orders.component';
import { DashboardComponent } from './dashboard.component';

describe('AdminOrdersComponent', () => {
  let admin: jasmine.SpyObj<AdminService>;
  let harness: RouterTestingHarness | undefined;

  async function open(url = '/orders') {
    harness ??= await RouterTestingHarness.create();
    await harness.navigateByUrl(url, AdminOrdersComponent);
    await harness.fixture.whenStable();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }
  const el = () => harness!.routeNativeElement as HTMLElement;

  beforeEach(() => {
    harness = undefined;
    admin = jasmine.createSpyObj('AdminService', ['orders']);
    admin.orders.and.returnValue(of(paged([orderSummary(), orderSummary({ id: 8, orderNumber: 'HMB-20260102-XYZ789', customerName: 'Ravi', orderStatus: 'Delivered' })], 1, 10)));
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: 'orders', component: AdminOrdersComponent }]), { provide: AdminService, useValue: admin }],
    });
  });

  it('lists all orders with customer, total and status', async () => {
    await open();
    const content = el().textContent ?? '';
    expect(admin.orders).toHaveBeenCalledWith({ status: '', search: '', page: 1, pageSize: 10 });
    expect(content).toContain('HMB-20260101-ABC123');
    expect(content).toContain('Asha Rao');
    expect(content).toContain('₹340.00');
    expect(content).toContain('Pending');
    expect(content).toContain('Delivered');
  });

  it('filters by status from the URL', async () => {
    await open('/orders?status=Confirmed');
    expect(admin.orders).toHaveBeenCalledWith(jasmine.objectContaining({ status: 'Confirmed' }));
  });

  it('ignores unknown statuses in the URL', async () => {
    await open('/orders?status=Bogus');
    expect(admin.orders).toHaveBeenCalledWith(jasmine.objectContaining({ status: '' }));
  });

  it('searches by order number', async () => {
    await open();
    const input = el().querySelector('input[type="search"]') as HTMLInputElement;
    input.value = 'HMB-20260102';
    input.dispatchEvent(new Event('input'));
    await new Promise((resolve) => setTimeout(resolve, 450));
    await harness!.fixture.whenStable();
    harness!.detectChanges();
    expect(admin.orders).toHaveBeenCalledWith(jasmine.objectContaining({ search: 'HMB-20260102' }));
  });

  it('shows an empty state when no orders match', async () => {
    admin.orders.and.returnValue(of(paged([], 1, 10)));
    await open('/orders?q=nothing');
    expect(el().textContent).toContain('No orders found');
  });

  it('shows an error state', async () => {
    admin.orders.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await open();
    expect(el().querySelector('[role="alert"]')).toBeTruthy();
  });
});

describe('AdminOrderDetailComponent', () => {
  let fixture: ComponentFixture<AdminOrderDetailComponent>;
  let admin: jasmine.SpyObj<AdminService>;
  let notifier: jasmine.SpyObj<NotificationService>;
  let confirm: { confirm: jasmine.Spy };

  async function open(o = order()) {
    admin.order.and.returnValue(of(o));
    fixture = TestBed.createComponent(AdminOrderDetailComponent);
    fixture.componentRef.setInput('id', String(o.id));
    await settle(fixture);
  }

  beforeEach(() => {
    admin = jasmine.createSpyObj('AdminService', ['order', 'updateOrderStatus']);
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    confirm = { confirm: jasmine.createSpy('confirm').and.returnValue(of(true)) };
    TestBed.configureTestingModule({
      imports: [AdminOrderDetailComponent],
      providers: [
        provideRouter([]),
        { provide: AdminService, useValue: admin },
        { provide: NotificationService, useValue: notifier },
        { provide: ConfirmService, useValue: confirm },
      ],
    });
  });

  it('shows customer contact, delivery address, ordered products, customisation and instructions', async () => {
    await open();
    const content = text(fixture);
    expect(content).toContain('Asha Rao');
    expect(content).toContain('9876543210');
    expect(content).toContain('asha@example.com');
    expect(content).toContain('12 MG Road');
    expect(content).toContain('560001');
    expect(content).toContain('Butter Biscuits');
    expect(content).toContain('Sugar level: Less Sugar');
    expect(content).toContain('Extra crisp');
  });

  it('only offers the transitions the API allows', async () => {
    await open(order({ allowedNextStatuses: ['Confirmed', 'Cancelled'] }));
    const labels = all(fixture, '.status-panel button').map((b) => b.textContent?.trim());
    expect(labels.some((l) => l?.includes('Mark as Confirmed'))).toBeTrue();
    expect(labels.some((l) => l?.includes('Cancel order'))).toBeTrue();
    expect(labels.some((l) => l?.includes('Delivered'))).toBeFalse();
  });

  it('updates the status and shows the new state', async () => {
    admin.updateOrderStatus.and.returnValue(of(order({ orderStatus: 'Confirmed', allowedNextStatuses: ['Preparing', 'Cancelled'] })));
    await open();
    (all(fixture, '.status-panel button').find((b) => b.textContent?.includes('Mark as Confirmed')) as HTMLButtonElement).click();
    await settle(fixture);

    expect(admin.updateOrderStatus).toHaveBeenCalledWith(7, 'Confirmed');
    expect(notifier.success).toHaveBeenCalledWith('Order is now Confirmed.');
    expect(text(fixture)).toContain('Mark as Preparing');
  });

  it('does nothing if the admin declines the confirmation', async () => {
    confirm.confirm.and.returnValue(of(false));
    await open();
    (all(fixture, '.status-panel button')[0] as HTMLButtonElement).click();
    expect(admin.updateOrderStatus).not.toHaveBeenCalled();
  });

  it('shows the API error for invalid transitions (422)', async () => {
    admin.updateOrderStatus.and.returnValue(
      throwError(() => new HttpErrorResponse({ status: 422, error: { detail: 'Cannot move from Pending to Delivered.' } })),
    );
    await open();
    (all(fixture, '.status-panel button')[0] as HTMLButtonElement).click();
    await settle(fixture);
    expect(notifier.error).toHaveBeenCalledWith('Cannot move from Pending to Delivered.');
  });

  it('shows terminal orders as read-only', async () => {
    await open(order({ orderStatus: 'Delivered', allowedNextStatuses: [] }));
    expect(text(fixture)).toContain('can no longer be changed');
  });
});

describe('DashboardComponent', () => {
  it('shows product and order statistics and recent orders', async () => {
    const admin = jasmine.createSpyObj('AdminService', ['dashboard']);
    admin.dashboard.and.returnValue(
      of({
        totalProducts: 12,
        availableProducts: 9,
        outOfStockProducts: 3,
        totalOrders: 40,
        pendingOrders: 5,
        confirmedOrders: 7,
        deliveredOrders: 25,
        recentOrders: [orderSummary()],
      }),
    );
    TestBed.configureTestingModule({
      imports: [DashboardComponent],
      providers: [provideRouter([]), { provide: AdminService, useValue: admin }],
    });
    const fixture = TestBed.createComponent(DashboardComponent);
    await settle(fixture);

    const stats = all(fixture, '.stat').map((s) => `${s.querySelector('.value')?.textContent?.trim()} ${s.querySelector('.label')?.textContent?.trim()}`);
    expect(stats).toEqual([
      '12 Total products',
      '9 Available products',
      '3 Out-of-stock products',
      '40 Total orders',
      '5 Pending orders',
      '7 Confirmed orders',
      '25 Delivered orders',
    ]);
    expect(text(fixture)).toContain('HMB-20260101-ABC123');
  });
});
