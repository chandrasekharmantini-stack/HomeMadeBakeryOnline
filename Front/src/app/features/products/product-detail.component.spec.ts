import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProductService } from '../../core/services/product.service';
import { cart, product } from '../../testing/factories';
import { all, settle, text } from '../../testing/dom';
import { ProductDetailComponent } from './product-detail.component';

describe('ProductDetailComponent', () => {
  let fixture: ComponentFixture<ProductDetailComponent>;
  let products: jasmine.SpyObj<ProductService>;
  let cartService: jasmine.SpyObj<CartService>;
  let notifier: jasmine.SpyObj<NotificationService>;
  let auth: { isLoggedIn: ReturnType<typeof signal<boolean>>; isCustomer: ReturnType<typeof signal<boolean>> };
  let router: Router;

  async function open(p = product()) {
    products.get.and.returnValue(of(p));
    fixture = TestBed.createComponent(ProductDetailComponent);
    fixture.componentRef.setInput('id', String(p.id));
    await settle(fixture);
  }

  const addButton = () => fixture.nativeElement.querySelector('button.add') as HTMLButtonElement;
  const radio = (label: string) =>
    all(fixture, 'mat-radio-button').find((r) => r.textContent?.includes(label))!.querySelector('input') as HTMLInputElement;

  beforeEach(() => {
    products = jasmine.createSpyObj('ProductService', ['get']);
    cartService = jasmine.createSpyObj('CartService', ['add']);
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    auth = { isLoggedIn: signal(true), isCustomer: signal(true) };
    TestBed.configureTestingModule({
      imports: [ProductDetailComponent],
      providers: [
        provideRouter([]),
        { provide: ProductService, useValue: products },
        { provide: CartService, useValue: cartService },
        { provide: AuthService, useValue: auth },
        { provide: NotificationService, useValue: notifier },
      ],
    });
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
  });

  it('shows name, description, price, ingredients and stock', async () => {
    await open();
    const content = text(fixture);
    expect(content).toContain('Butter Biscuits');
    expect(content).toContain('Crisp and buttery.');
    expect(content).toContain('₹150.00');
    expect(content).toContain('Flour');
    expect(content).toContain('Butter');
    expect(content).toContain('In stock – 20 available');
    expect(fixture.nativeElement.querySelector('.main img').getAttribute('src')).toContain('/uploads/butter.jpg');
  });

  it('shows the complete long description without truncation, keeping paragraphs', async () => {
    const long = `${'Topped with crunchy cashews and almonds. '.repeat(120)}\nMade with love and quality ingredients!`;
    await open(product({ description: long }));
    const desc = fixture.nativeElement.querySelector('.desc') as HTMLElement;
    expect(desc.textContent).toBe(long);
    expect(getComputedStyle(desc).whiteSpace).toBe('pre-line');
    expect(getComputedStyle(desc).webkitLineClamp === 'none' || getComputedStyle(desc).webkitLineClamp === '').toBeTrue();
  });

  it('still renders products that have no description', async () => {
    await open(product({ description: null }));
    expect(fixture.nativeElement.querySelector('.desc')).toBeNull();
    expect(text(fixture)).toContain('Butter Biscuits');
    expect(text(fixture)).toContain('₹150.00');
  });

  it('only shows the customisation options configured and active for the product', async () => {
    await open();
    const content = text(fixture);
    expect(content).toContain('Sugar level');
    expect(content).toContain('Regular Sugar');
    expect(content).toContain('Less Sugar');
    expect(content).not.toContain('Sugar-Free');
    expect(content).not.toContain('Salt level');
  });

  it('hides customisation and special instructions for products that do not offer them', async () => {
    await open(product({ customisationGroups: [], allowSpecialInstructions: false }));
    expect(fixture.nativeElement.querySelector('fieldset')).toBeNull();
    expect(fixture.nativeElement.querySelector('textarea')).toBeNull();
  });

  it('requires a choice for required groups before adding to the cart', async () => {
    await open();
    addButton().click();
    await settle(fixture);
    expect(cartService.add).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('Please choose an option for Sugar level.');
  });

  it('adds the chosen options, quantity and instructions to the cart', async () => {
    cartService.add.and.returnValue(of(cart()));
    await open();

    radio('Less Sugar').click();
    const notes = fixture.nativeElement.querySelector('textarea') as HTMLTextAreaElement;
    notes.value = '  No nuts please ';
    notes.dispatchEvent(new Event('input'));
    (fixture.nativeElement.querySelector('button[aria-label="Increase quantity"]') as HTMLButtonElement).click();
    await settle(fixture);

    addButton().click();
    await settle(fixture);

    expect(cartService.add).toHaveBeenCalledWith({ productId: 1, quantity: 2, optionIds: [101], specialInstructions: 'No nuts please' });
    expect(notifier.success).toHaveBeenCalled();
  });

  it('limits the quantity to the available stock', async () => {
    await open(product({ availableQuantity: 2, customisationGroups: [] }));
    const plus = () => fixture.nativeElement.querySelector('button[aria-label="Increase quantity"]') as HTMLButtonElement;
    plus().click();
    await settle(fixture);
    expect(plus().disabled).toBeTrue();
  });

  it('shows out of stock and prevents adding', async () => {
    await open(product({ inStock: false, availableQuantity: 0, customisationGroups: [] }));
    expect(text(fixture)).toContain('Currently out of stock');
    expect(addButton().disabled).toBeTrue();
  });

  it('sends guests to login with a return URL', async () => {
    auth.isLoggedIn.set(false);
    await open(product({ customisationGroups: [] }));
    addButton().click();
    await settle(fixture);
    expect(cartService.add).not.toHaveBeenCalled();
    expect(router.navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: jasmine.any(String) } });
  });

  it('stops admins from adding to a cart', async () => {
    auth.isCustomer.set(false);
    await open(product({ customisationGroups: [] }));
    addButton().click();
    await settle(fixture);
    expect(cartService.add).not.toHaveBeenCalled();
    expect(notifier.info).toHaveBeenCalled();
  });

  it('shows the backend message if adding fails', async () => {
    cartService.add.and.returnValue(
      throwError(() => new HttpErrorResponse({ status: 409, error: { detail: 'Insufficient stock for Butter Biscuits.' } })),
    );
    await open(product({ customisationGroups: [] }));
    addButton().click();
    await settle(fixture);
    expect(notifier.error).toHaveBeenCalledWith('Insufficient stock for Butter Biscuits.');
  });

  it('shows a not-found state for unknown products', async () => {
    products.get.and.returnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
    fixture = TestBed.createComponent(ProductDetailComponent);
    fixture.componentRef.setInput('id', '999');
    await settle(fixture);
    expect(text(fixture)).toContain('Product not found');
  });
});
