import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of, throwError } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { ProductService } from '../../core/services/product.service';
import { QuickAddService } from '../../core/services/quick-add.service';
import { listItem } from '../../testing/factories';
import { ShopComponent } from './shop.component';
import { signal } from '@angular/core';

describe('ShopComponent (product listing)', () => {
  let products: jasmine.SpyObj<ProductService>;
  let quickAdd: { add: jasmine.Spy; addingProductId: ReturnType<typeof signal<number | null>> };
  let harness: RouterTestingHarness | undefined;

  const categories = [
    { id: 1, name: 'Butter Biscuits' },
    { id: 3, name: 'Cupcakes' },
  ];

  /** One harness per test: later calls navigate the same shop page to a new URL. */
  async function open(url = '/shop') {
    harness ??= await RouterTestingHarness.create();
    await harness.navigateByUrl(url, ShopComponent);
    await harness.fixture.whenStable();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  const el = () => harness!.routeNativeElement as HTMLElement;
  const names = () => Array.from(el().querySelectorAll('.name a')).map((a) => a.textContent?.trim());

  beforeEach(() => {
    harness = undefined;
    products = jasmine.createSpyObj('ProductService', ['categories', 'listAll']);
    products.categories.and.returnValue(of(categories));
    quickAdd = { add: jasmine.createSpy('add'), addingProductId: signal<number | null>(null) };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'shop', component: ShopComponent }]),
        { provide: ProductService, useValue: products },
        { provide: QuickAddService, useValue: quickAdd },
      ],
    });
  });

  it('renders cards with name, price, availability and actions', async () => {
    products.listAll.and.returnValue(of([listItem({ id: 1, name: 'Butter Biscuits', price: 150 })]));
    await open();

    const card = el().querySelector('app-product-card') as HTMLElement;
    expect(card.textContent).toContain('Butter Biscuits');
    expect(card.textContent).toContain('₹150.00');
    expect(card.textContent).toContain('In stock');
    expect(card.textContent).toContain('View Details');
    expect(card.textContent).toContain('Add to Cart');
    expect(card.querySelector('img')?.getAttribute('src')).toContain('/uploads/butter.jpg');
  });

  it('shows a short preview of the description on the card and none when there is no description', async () => {
    const long = 'Enjoy our homemade biscuits. '.repeat(40);
    products.listAll.and.returnValue(of([listItem({ id: 1, description: long }), listItem({ id: 2, name: 'Plain', description: null })]));
    await open();

    const cards = Array.from(el().querySelectorAll('app-product-card')) as HTMLElement[];
    const preview = cards[0].querySelector('.preview')?.textContent ?? '';
    expect(preview.startsWith('Enjoy our homemade biscuits.')).toBeTrue();
    expect(preview.endsWith('…')).toBeTrue();
    expect(preview.length).toBeLessThanOrEqual(161);
    expect(cards[1].querySelector('.preview')).toBeNull();
    expect(cards[1].textContent).toContain('Plain');
  });

  it('shows out-of-stock products and disables Add to Cart', async () => {
    products.listAll.and.returnValue(of([listItem({ id: 2, name: 'Cupcakes', inStock: false, availableQuantity: 0 })]));
    await open();

    const card = el().querySelector('app-product-card') as HTMLElement;
    expect(card.textContent).toContain('Out of stock');
    const addButton = Array.from(card.querySelectorAll('button')).find((b) => b.textContent?.includes('Add to Cart')) as HTMLButtonElement;
    expect(addButton.disabled).toBeTrue();
  });

  it('adds a product to the cart from its card', async () => {
    const item = listItem({ id: 4, name: 'Oats Biscuits' });
    products.listAll.and.returnValue(of([item]));
    await open();

    const addButton = Array.from(el().querySelectorAll('button')).find((b) => b.textContent?.includes('Add to Cart')) as HTMLButtonElement;
    addButton.click();
    expect(quickAdd.add).toHaveBeenCalledWith(item);
  });

  it('filters by category from the URL', async () => {
    products.listAll.and.returnValue(of([listItem({ id: 3, name: 'Cupcakes', categoryId: 3 })]));
    await open('/shop?category=3');
    expect(products.listAll).toHaveBeenCalledWith({ categoryId: 3, search: '' });
  });

  it('searches with a debounce and sends the term to the API', async () => {
    products.listAll.and.returnValue(of([listItem()]));
    await open();

    const input = el().querySelector('input[type="search"]') as HTMLInputElement;
    input.value = 'choco';
    input.dispatchEvent(new Event('input'));
    await new Promise((resolve) => setTimeout(resolve, 450));
    await harness!.fixture.whenStable();
    harness!.detectChanges();

    expect(products.listAll).toHaveBeenCalledWith({ categoryId: null, search: 'choco' });
  });

  it('sorts by price ascending and descending', async () => {
    const items = [
      listItem({ id: 1, name: 'Mid', price: 200 }),
      listItem({ id: 2, name: 'Cheap', price: 50 }),
      listItem({ id: 3, name: 'Dear', price: 400 }),
    ];
    products.listAll.and.returnValue(of(items));

    await open('/shop?sort=price-asc');
    expect(names()).toEqual(['Cheap', 'Mid', 'Dear']);

    await open('/shop?sort=price-desc');
    expect(names()).toEqual(['Dear', 'Mid', 'Cheap']);
  });

  it('paginates 12 products per page', async () => {
    const items = Array.from({ length: 15 }, (_, i) => listItem({ id: i + 1, name: `Item ${i + 1}` }));
    products.listAll.and.returnValue(of(items));

    await open();
    expect(el().querySelectorAll('app-product-card').length).toBe(12);
    expect(el().querySelector('mat-paginator')).toBeTruthy();

    await open('/shop?page=2');
    expect(names()).toEqual(['Item 13', 'Item 14', 'Item 15']);
  });

  it('shows an empty state when nothing matches', async () => {
    products.listAll.and.returnValue(of([]));
    await open('/shop?q=zzz');
    expect(el().textContent).toContain('No products found');
    expect(el().textContent).toContain('Clear filters');
  });

  it('shows an error with retry when the API fails', async () => {
    products.listAll.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await open();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('server');

    products.listAll.and.returnValue(of([listItem()]));
    (Array.from(el().querySelectorAll('button')).find((b) => b.textContent?.includes('Try again')) as HTMLButtonElement).click();
    await harness!.fixture.whenStable();
    harness!.detectChanges();
    expect(el().querySelector('app-product-card')).toBeTruthy();
  });
});
