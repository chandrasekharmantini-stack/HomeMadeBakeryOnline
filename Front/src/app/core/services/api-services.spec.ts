import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { cart, listItem, paged } from '../../testing/factories';
import { AddressService } from './address.service';
import { AdminService } from './admin.service';
import { AuthService } from './auth.service';
import { CartService } from './cart.service';
import { ContactService } from './contact.service';
import { OrderService } from './order.service';
import { ProductService } from './product.service';

const api = `${environment.apiBaseUrl}/api`;

describe('API services (contract with the ASP.NET Core backend)', () => {
  let http: HttpTestingController;
  let auth: { isLoggedIn: ReturnType<typeof signal<boolean>>; isCustomer: ReturnType<typeof signal<boolean>> };

  beforeEach(() => {
    auth = { isLoggedIn: signal(false), isCustomer: signal(false) };
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: AuthService, useValue: auth }],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  describe('ProductService', () => {
    it('sends category, search and paging parameters', () => {
      TestBed.inject(ProductService).list({ categoryId: 3, search: ' cake ', page: 2, pageSize: 12 }).subscribe();
      const req = http.expectOne((r) => r.url === `${api}/products`);
      expect(req.request.params.get('categoryId')).toBe('3');
      expect(req.request.params.get('search')).toBe('cake');
      expect(req.request.params.get('page')).toBe('2');
      expect(req.request.params.get('pageSize')).toBe('12');
      req.flush(paged([listItem()]));
    });

    it('listAll walks every page', () => {
      let result: unknown[] = [];
      TestBed.inject(ProductService)
        .listAll({})
        .subscribe((items) => (result = items));
      http.expectOne((r) => r.url === `${api}/products` && r.params.get('page') === '1').flush({ ...paged([listItem({ id: 1 })], 1, 100, 150), totalPages: 2 });
      http.expectOne((r) => r.url === `${api}/products` && r.params.get('page') === '2').flush({ ...paged([listItem({ id: 2 })], 2, 100, 150), totalPages: 2 });
      expect(result.length).toBe(2);
    });

    it('loads categories and product details', () => {
      const service = TestBed.inject(ProductService);
      service.categories().subscribe();
      http.expectOne(`${api}/categories`).flush([]);
      service.get(4).subscribe();
      http.expectOne(`${api}/products/4`).flush({});
    });
  });

  describe('CartService', () => {
    it('does not load a cart for guests and admins', () => {
      TestBed.inject(CartService);
      TestBed.tick();
      http.expectNone(`${api}/cart`);
    });

    it('loads the cart for a signed-in customer and updates the badge count', () => {
      auth.isLoggedIn.set(true);
      auth.isCustomer.set(true);
      const service = TestBed.inject(CartService);
      TestBed.tick();
      http.expectOne(`${api}/cart`).flush(cart({ itemCount: 3 }));
      expect(service.itemCount()).toBe(3);
    });

    it('uses the documented endpoints for add, update, remove and clear', () => {
      const service = TestBed.inject(CartService);
      service.add({ productId: 1, quantity: 2, optionIds: [5], specialInstructions: 'x' }).subscribe();
      const add = http.expectOne(`${api}/cart/items`);
      expect(add.request.method).toBe('POST');
      expect(add.request.body).toEqual({ productId: 1, quantity: 2, optionIds: [5], specialInstructions: 'x' });
      add.flush(cart());

      service.updateQuantity(9, 4).subscribe();
      const put = http.expectOne(`${api}/cart/items/9`);
      expect(put.request.method).toBe('PUT');
      expect(put.request.body).toEqual({ quantity: 4 });
      put.flush(cart());

      service.remove(9).subscribe();
      expect(http.expectOne(`${api}/cart/items/9`).request.method).toBe('DELETE');

      service.clear().subscribe();
      expect(http.expectOne(`${api}/cart`).request.method).toBe('DELETE');
    });

    it('never sends prices to the server', () => {
      TestBed.inject(CartService).add({ productId: 1, quantity: 1 }).subscribe();
      const body = http.expectOne(`${api}/cart/items`).request.body;
      expect(Object.keys(body)).not.toContain('price');
      expect(Object.keys(body)).not.toContain('unitPrice');
    });
  });

  describe('AddressService', () => {
    it('uses the documented endpoints', () => {
      const service = TestBed.inject(AddressService);
      service.list().subscribe();
      http.expectOne(`${api}/addresses`);
      service.setDefault(3).subscribe();
      expect(http.expectOne(`${api}/addresses/3/default`).request.method).toBe('PUT');
      service.delete(3).subscribe();
      expect(http.expectOne(`${api}/addresses/3`).request.method).toBe('DELETE');
      service.update(3, { addressLine1: 'a', addressLine2: null, city: 'c', state: 's', pincode: '560001', landmark: null, addressType: 'Home', isDefault: false }).subscribe();
      expect(http.expectOne(`${api}/addresses/3`).request.method).toBe('PUT');
    });
  });

  describe('ContactService', () => {
    it('submits a customer enquiry to the public contact endpoint', () => {
      TestBed.inject(ContactService)
        .submit({ fullName: 'Asha', email: 'asha@example.com', phone: null, message: 'A question about a cake.' })
        .subscribe();
      const req = http.expectOne(`${api}/contact/enquiries`);
      expect(req.request.method).toBe('POST');
      expect(req.request.body).toEqual({
        fullName: 'Asha',
        email: 'asha@example.com',
        phone: null,
        message: 'A question about a cake.',
      });
      req.flush({ message: 'Your enquiry has been sent.' });
    });
  });

  describe('OrderService', () => {
    it('places orders from the server-side cart for a chosen address', () => {
      TestBed.inject(OrderService).place(5).subscribe();
      const req = http.expectOne(`${api}/orders`);
      expect(req.request.body).toEqual({ addressId: 5, paymentMethod: 'CashOnDelivery' });
    });

    it('lists own orders with paging and fetches details', () => {
      const service = TestBed.inject(OrderService);
      service.list(2, 10).subscribe();
      const req = http.expectOne((r) => r.url === `${api}/orders`);
      expect(req.request.params.get('page')).toBe('2');
      service.get(7).subscribe();
      http.expectOne(`${api}/orders/7`);
    });
  });

  describe('AdminService', () => {
    it('calls the admin order endpoints', () => {
      const service = TestBed.inject(AdminService);
      service.dashboard().subscribe();
      http.expectOne(`${api}/admin/dashboard`);

      service.orders({ status: 'Pending', search: 'HMB', page: 3, pageSize: 10 }).subscribe();
      const list = http.expectOne((r) => r.url === `${api}/admin/orders`);
      expect(list.request.params.get('status')).toBe('Pending');
      expect(list.request.params.get('search')).toBe('HMB');

      service.updateOrderStatus(7, 'Confirmed').subscribe();
      const patch = http.expectOne(`${api}/admin/orders/7/status`);
      expect(patch.request.method).toBe('PATCH');
      expect(patch.request.body).toEqual({ status: 'Confirmed' });
    });

    it('manages products, stock, images and customisation through the documented endpoints', () => {
      const service = TestBed.inject(AdminService);
      service.updateStock(1, { adjustBy: -2 }).subscribe();
      const stock = http.expectOne(`${api}/products/1/stock`);
      expect(stock.request.method).toBe('PATCH');
      expect(stock.request.body).toEqual({ adjustBy: -2 });

      service.uploadImage(1, new File(['x'], 'a.png', { type: 'image/png' }), true).subscribe();
      const upload = http.expectOne(`${api}/products/1/images`);
      expect(upload.request.body instanceof FormData).toBeTrue();
      expect((upload.request.body as FormData).get('isPrimary')).toBe('true');

      service.deleteImage(1, 4).subscribe();
      expect(http.expectOne(`${api}/products/1/images/4`).request.method).toBe('DELETE');

      service.createGroup(1, { name: 'Sugar level', isRequired: true, sortOrder: 1, options: [] }).subscribe();
      http.expectOne(`${api}/products/1/customisation-groups`);

      service.updateOption(1, 2, 3, { name: 'x', sortOrder: 1, isActive: false }).subscribe();
      expect(http.expectOne(`${api}/products/1/customisation-groups/2/options/3`).request.method).toBe('PUT');

      service.deleteProduct(1).subscribe();
      expect(http.expectOne(`${api}/products/1`).request.method).toBe('DELETE');
    });
  });
});
