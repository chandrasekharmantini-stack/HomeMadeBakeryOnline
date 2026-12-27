import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProductService } from '../../core/services/product.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { all, setValue, settle, submit, text } from '../../testing/dom';
import { listItem, paged, product } from '../../testing/factories';
import { AdminProductsComponent } from './admin-products.component';
import { CustomisationEditorComponent } from './customisation-editor.component';
import { ProductFormComponent, validateImageFile } from './product-form.component';

const categories = [
  { id: 1, name: 'Butter Biscuits' },
  { id: 3, name: 'Cupcakes' },
];

describe('AdminProductsComponent', () => {
  let fixture: ComponentFixture<AdminProductsComponent>;
  let admin: jasmine.SpyObj<AdminService>;
  let notifier: jasmine.SpyObj<NotificationService>;
  let dialog: { open: jasmine.Spy };

  async function open(items = [listItem(), listItem({ id: 2, name: 'Cupcakes', isAvailable: false, inStock: false })]) {
    admin.products.and.returnValue(of(paged(items, 1, 10)));
    fixture = TestBed.createComponent(AdminProductsComponent);
    await settle(fixture);
  }

  beforeEach(() => {
    admin = jasmine.createSpyObj('AdminService', ['products', 'updateStock', 'deleteProduct']);
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    dialog = { open: jasmine.createSpy('open').and.returnValue({ afterClosed: () => of(product()) }) };
    TestBed.configureTestingModule({
      imports: [AdminProductsComponent],
      providers: [
        provideRouter([]),
        { provide: AdminService, useValue: admin },
        { provide: ProductService, useValue: { categories: () => of(categories) } },
        { provide: NotificationService, useValue: notifier },
        { provide: MatDialog, useValue: dialog },
        { provide: ConfirmService, useValue: { confirm: () => of(true) } },
      ],
    });
  });

  it('lists all products with price, stock and status (including inactive ones)', async () => {
    await open();
    const content = text(fixture);
    expect(admin.products).toHaveBeenCalledWith('', null, 1, 10);
    expect(content).toContain('Butter Biscuits');
    expect(content).toContain('₹150.00');
    expect(content).toContain('Available');
    expect(content).toContain('Inactive');
  });

  it('shows an empty state with an add-product action', async () => {
    await open([]);
    expect(text(fixture)).toContain('No products found');
    expect(fixture.nativeElement.querySelector('a[href="/admin/products/new"]')).toBeTruthy();
  });

  it('deactivates an active product', async () => {
    admin.updateStock.and.returnValue(of(product({ isAvailable: false })));
    await open([listItem({ id: 1 })]);
    (fixture.nativeElement.querySelector('button[aria-label^="Actions for"]') as HTMLButtonElement).click();
    await settle(fixture);
    const deactivate = Array.from(document.querySelectorAll('button[mat-menu-item]')).find((b) => b.textContent?.includes('Deactivate')) as HTMLButtonElement;
    deactivate.click();
    expect(admin.updateStock).toHaveBeenCalledWith(1, { isAvailable: false });
    expect(notifier.success).toHaveBeenCalledWith(jasmine.stringContaining('inactive'));
  });

  it('deletes a product after confirmation', async () => {
    admin.deleteProduct.and.returnValue(of(undefined));
    await open([listItem({ id: 1 })]);
    (fixture.nativeElement.querySelector('button[aria-label^="Actions for"]') as HTMLButtonElement).click();
    await settle(fixture);
    (Array.from(document.querySelectorAll('button[mat-menu-item]')).find((b) => b.textContent?.includes('Delete')) as HTMLButtonElement).click();
    expect(admin.deleteProduct).toHaveBeenCalledWith(1);
  });

  it('opens the stock dialog and reloads afterwards', async () => {
    await open([listItem({ id: 1 })]);
    (fixture.nativeElement.querySelector('button[aria-label^="Actions for"]') as HTMLButtonElement).click();
    await settle(fixture);
    (Array.from(document.querySelectorAll('button[mat-menu-item]')).find((b) => b.textContent?.includes('Update stock')) as HTMLButtonElement).click();
    expect(dialog.open).toHaveBeenCalled();
    expect(admin.products).toHaveBeenCalledTimes(2);
  });

  it('searches the catalogue by name', async () => {
    await open();
    setValue(fixture, 'input[type="search"]', 'oats');
    await new Promise((resolve) => setTimeout(resolve, 450));
    await settle(fixture);
    expect(admin.products).toHaveBeenCalledWith('oats', null, 1, 10);
  });

  it('shows an error when the API fails', async () => {
    admin.products.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    fixture = TestBed.createComponent(AdminProductsComponent);
    await settle(fixture);
    expect(all(fixture, '[role="alert"]').length).toBe(1);
  });
});

describe('ProductFormComponent', () => {
  let fixture: ComponentFixture<ProductFormComponent>;
  let admin: jasmine.SpyObj<AdminService>;
  let products: jasmine.SpyObj<ProductService>;
  let notifier: jasmine.SpyObj<NotificationService>;
  let router: Router;

  async function open(id?: string) {
    fixture = TestBed.createComponent(ProductFormComponent);
    if (id) fixture.componentRef.setInput('id', id);
    await settle(fixture);
  }

  const form = () => fixture.componentInstance['form'];

  function fillValid() {
    setValue(fixture, 'input[formControlName="name"]', ' Chocolate Cookies ');
    setValue(fixture, 'textarea[formControlName="description"]', 'Rich and fudgy.');
    setValue(fixture, 'input[formControlName="unit"]', 'pack of 12');
    setValue(fixture, 'input[formControlName="price"]', '249.5');
    setValue(fixture, 'input[formControlName="availableQuantity"]', '30');
    form().controls.categoryId.setValue(3);
  }

  beforeEach(() => {
    admin = jasmine.createSpyObj('AdminService', ['createProduct', 'updateProduct', 'uploadImage', 'deleteImage', 'createGroup']);
    products = jasmine.createSpyObj('ProductService', ['categories', 'get']);
    products.categories.and.returnValue(of(categories));
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    TestBed.configureTestingModule({
      imports: [ProductFormComponent],
      providers: [
        provideRouter([]),
        { provide: AdminService, useValue: admin },
        { provide: ProductService, useValue: products },
        { provide: NotificationService, useValue: notifier },
        { provide: ConfirmService, useValue: { confirm: () => of(true) } },
      ],
    });
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
  });

  it('validates required fields, price and quantity', async () => {
    await open();
    submit(fixture);
    await settle(fixture);
    expect(admin.createProduct).not.toHaveBeenCalled();
    const content = text(fixture);
    expect(content).toContain('Product name is required.');
    expect(content).toContain('Category is required.');
    expect(content).toContain('Price is required.');
    expect(content).toContain('Unit is required.');

    setValue(fixture, 'input[formControlName="price"]', '0');
    setValue(fixture, 'input[formControlName="availableQuantity"]', '-1');
    await settle(fixture);
    expect(form().controls.price.hasError('min')).toBeTrue();
    expect(form().controls.availableQuantity.hasError('min')).toBeTrue();
  });

  it('shows the description textarea right below the product name with the placeholder', async () => {
    await open();
    const controls = all(fixture, 'input[formControlName], textarea[formControlName]').map((e) => e.getAttribute('formControlName'));
    expect(controls.indexOf('description')).toBe(controls.indexOf('name') + 1);
    const textarea = fixture.nativeElement.querySelector('textarea[formControlName="description"]') as HTMLTextAreaElement;
    expect(textarea.placeholder).toBe('Enter detailed product description...');
    expect(textarea.hasAttribute('maxlength')).toBeFalse();
    expect(text(fixture)).toContain('Description');
  });

  it('accepts a long description without truncating it and sends it in the create request', async () => {
    admin.createProduct.and.returnValue(of(product({ id: 55 })));
    await open();
    fillValid();
    const long = `${'Freshly baked half moon biscuits. '.repeat(150)}\nSecond paragraph.`;
    setValue(fixture, 'textarea[formControlName="description"]', long);
    await settle(fixture);
    expect(form().controls.description.value.length).toBe(long.length);
    expect(form().controls.description.valid).toBeTrue();

    submit(fixture);
    await settle(fixture);
    expect(admin.createProduct.calls.mostRecent().args[0].description).toBe(long.trim());
  });

  it('allows the description to be left empty (optional)', async () => {
    admin.createProduct.and.returnValue(of(product({ id: 56 })));
    await open();
    fillValid();
    setValue(fixture, 'textarea[formControlName="description"]', '');
    submit(fixture);
    await settle(fixture);
    expect(admin.createProduct.calls.mostRecent().args[0].description).toBe('');
  });

  it('rejects a description above the API limit of 20,000 characters', async () => {
    await open();
    setValue(fixture, 'textarea[formControlName="description"]', 'x'.repeat(20001));
    await settle(fixture);
    expect(form().controls.description.hasError('maxlength')).toBeTrue();
  });

  it('loads, edits and saves an existing description in the update request', async () => {
    products.get.and.returnValue(of(product({ id: 8, description: 'Old text' })));
    admin.updateProduct.and.returnValue(of(product({ id: 8 })));
    await open('8');
    expect(form().controls.description.value).toBe('Old text');

    setValue(fixture, 'textarea[formControlName="description"]', 'New and improved description.');
    submit(fixture);
    await settle(fixture);
    expect(admin.updateProduct).toHaveBeenCalledWith(8, jasmine.objectContaining({ description: 'New and improved description.' }));
  });

  it('sends an empty string (not null) when an existing description is cleared, so the API clears it', async () => {
    products.get.and.returnValue(of(product({ id: 8, description: 'Old text' })));
    admin.updateProduct.and.returnValue(of(product({ id: 8 })));
    await open('8');
    setValue(fixture, 'textarea[formControlName="description"]', '');
    submit(fixture);
    await settle(fixture);
    expect(admin.updateProduct.calls.mostRecent().args[1].description).toBe('');
  });

  it('opens products that have no description', async () => {
    products.get.and.returnValue(of(product({ id: 9, description: null })));
    await open('9');
    expect(form().controls.description.value).toBe('');
  });

  it('creates a product with ingredients and then uploads queued images and saves drafted options', async () => {
    const created = product({ id: 55 });
    admin.createProduct.and.returnValue(of(created));
    admin.uploadImage.and.returnValue(of(created));
    admin.createGroup.and.returnValue(of(created.customisationGroups[0]));
    spyOn(URL, 'createObjectURL').and.returnValue('blob:preview');
    await open();

    fillValid();
    fixture.componentInstance['addIngredient']('Cocoa');
    fixture.componentInstance['addIngredient']('Flour');
    fixture.componentInstance['pending'].set([{ file: new File(['x'], 'a.png', { type: 'image/png' }), previewUrl: 'blob:preview' }]);
    fixture.componentInstance['groups'].set([
      { id: -1, name: 'Sugar level', isRequired: true, sortOrder: 1, options: [{ id: -2, name: 'Less Sugar', sortOrder: 1, isActive: true }] },
    ]);
    submit(fixture);
    await settle(fixture);

    expect(admin.createProduct).toHaveBeenCalledWith({
      name: 'Chocolate Cookies',
      description: 'Rich and fudgy.',
      categoryId: 3,
      price: 249.5,
      availableQuantity: 30,
      unit: 'pack of 12',
      isAvailable: true,
      allowSpecialInstructions: false,
      ingredients: ['Cocoa', 'Flour'],
    });
    expect(admin.uploadImage).toHaveBeenCalledWith(55, jasmine.any(File), true);
    expect(admin.createGroup).toHaveBeenCalledWith(55, {
      name: 'Sugar level',
      isRequired: true,
      sortOrder: 1,
      options: [{ name: 'Less Sugar', sortOrder: 1 }],
    });
    expect(router.navigate).toHaveBeenCalledWith(['/admin/products']);
    expect(notifier.success).toHaveBeenCalledWith('Product created.');
  });

  it('shows backend validation messages on the fields', async () => {
    admin.createProduct.and.returnValue(
      throwError(() => new HttpErrorResponse({ status: 400, error: { errors: { name: ['Name must not exceed 150 characters.'] } } })),
    );
    await open();
    fillValid();
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('Name must not exceed 150 characters.');
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('loads an existing product for editing and saves changes', async () => {
    products.get.and.returnValue(of(product({ id: 8, name: 'Oats Biscuits', ingredients: ['Oats', 'Jaggery'] })));
    admin.updateProduct.and.returnValue(of(product({ id: 8 })));
    await open('8');

    expect(form().controls.name.value).toBe('Oats Biscuits');
    expect(text(fixture)).toContain('Edit product');
    expect(text(fixture)).toContain('Oats');
    expect(all(fixture, 'img').some((i) => i.getAttribute('src')?.includes('/uploads/butter.jpg'))).toBeTrue();

    form().controls.price.setValue(175);
    submit(fixture);
    await settle(fixture);
    expect(admin.updateProduct).toHaveBeenCalledWith(8, jasmine.objectContaining({ name: 'Oats Biscuits', price: 175, ingredients: ['Oats', 'Jaggery'] }));
    expect(router.navigate).toHaveBeenCalledWith(['/admin/products']);
  });

  it('uploads an image immediately for an existing product and shows the result', async () => {
    const withTwo = product({ id: 8, images: [{ id: 1, url: '/uploads/a.jpg', isPrimary: true }, { id: 2, url: '/uploads/b.jpg', isPrimary: false }] });
    products.get.and.returnValues(of(product({ id: 8 })), of(withTwo));
    admin.uploadImage.and.returnValue(of(withTwo));
    await open('8');

    const input = fixture.nativeElement.querySelector('input[type="file"]') as HTMLInputElement;
    const file = new File(['img'], 'b.jpg', { type: 'image/jpeg' });
    const transfer = new DataTransfer();
    transfer.items.add(file);
    input.files = transfer.files;
    input.dispatchEvent(new Event('change'));
    await settle(fixture);

    expect(admin.uploadImage).toHaveBeenCalledWith(8, file, false);
    expect(all(fixture, 'figure').length).toBe(2);
  });

  it('shows image previews for queued uploads on a new product', async () => {
    spyOn(URL, 'createObjectURL').and.returnValue('blob:abc');
    await open();
    const input = fixture.nativeElement.querySelector('input[type="file"]') as HTMLInputElement;
    const transfer = new DataTransfer();
    transfer.items.add(new File(['img'], 'cake.webp', { type: 'image/webp' }));
    input.files = transfer.files;
    input.dispatchEvent(new Event('change'));
    await settle(fixture);
    expect(all(fixture, 'figure img').map((i) => i.getAttribute('src'))).toEqual(['blob:abc']);
    expect(admin.uploadImage).not.toHaveBeenCalled();
  });

  it('rejects unsupported or oversized images before uploading', () => {
    expect(validateImageFile(new File(['x'], 'a.gif', { type: 'image/gif' }), 0)).toContain('JPEG, PNG or WebP');
    const big = new File([new Uint8Array(3 * 1024 * 1024)], 'big.png', { type: 'image/png' });
    expect(validateImageFile(big, 0)).toContain('2 MB');
    expect(validateImageFile(new File(['x'], 'a.png', { type: 'image/png' }), 5)).toContain('at most 5');
    expect(validateImageFile(new File(['x'], 'a.png', { type: 'image/png' }), 0)).toBeNull();
  });
});

describe('CustomisationEditorComponent', () => {
  let fixture: ComponentFixture<CustomisationEditorComponent>;
  let admin: jasmine.SpyObj<AdminService>;

  beforeEach(async () => {
    admin = jasmine.createSpyObj('AdminService', ['createGroup', 'updateGroup', 'deleteGroup', 'createOption', 'updateOption', 'deleteOption']);
    await TestBed.configureTestingModule({
      imports: [CustomisationEditorComponent],
      providers: [
        { provide: AdminService, useValue: admin },
        { provide: NotificationService, useValue: jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']) },
        { provide: ConfirmService, useValue: { confirm: () => of(true) } },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(CustomisationEditorComponent);
    await settle(fixture);
  });

  it('adds preset groups (sugar / salt) as local drafts for a new product', async () => {
    const preset = all(fixture, 'button').find((b) => b.textContent?.includes('Sugar level')) as HTMLButtonElement;
    preset.click();
    await settle(fixture);

    const groups = fixture.componentInstance.groups();
    expect(groups.length).toBe(1);
    expect(groups[0].options.map((o) => o.name)).toEqual(['Regular Sugar', 'Less Sugar', 'Sugar-Free']);
    expect(admin.createGroup).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('Regular Sugar');
    expect((all(fixture, 'button').find((b) => b.textContent?.includes('Sugar level')) as HTMLButtonElement).disabled).toBeTrue();
  });

  it('saves changes immediately through the API when the product exists', async () => {
    fixture.componentRef.setInput('productId', 9);
    const created = { id: 77, name: 'Salt level', isRequired: true, sortOrder: 1, options: [{ id: 1, name: 'Less Salt', sortOrder: 1, isActive: true }] };
    admin.createGroup.and.returnValue(of(created));
    await settle(fixture);

    (all(fixture, 'button').find((b) => b.textContent?.includes('Salt level')) as HTMLButtonElement).click();
    await settle(fixture);

    expect(admin.createGroup).toHaveBeenCalledWith(9, jasmine.objectContaining({ name: 'Salt level', isRequired: true }));
    expect(fixture.componentInstance.groups()).toEqual([created]);
  });

  it('adds a custom group and an option, and can hide an option', async () => {
    setValue(fixture, 'input[maxlength="100"]', 'Icing');
    (all(fixture, 'button').find((b) => b.textContent?.trim() === 'Add group') as HTMLButtonElement).click();
    await settle(fixture);
    expect(fixture.componentInstance.groups().map((g) => g.name)).toEqual(['Icing']);

    const optionInput = fixture.nativeElement.querySelector('.add-option input') as HTMLInputElement;
    optionInput.value = 'Vanilla';
    (fixture.nativeElement.querySelector('.add-option button') as HTMLButtonElement).click();
    await settle(fixture);
    expect(fixture.componentInstance.groups()[0].options.map((o) => o.name)).toEqual(['Vanilla']);

    (fixture.nativeElement.querySelector('button[aria-label="Hide Vanilla"]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(fixture.componentInstance.groups()[0].options[0].isActive).toBeFalse();
  });
});
