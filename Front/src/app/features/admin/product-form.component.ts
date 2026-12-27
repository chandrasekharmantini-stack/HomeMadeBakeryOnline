import { TextFieldModule } from '@angular/cdk/text-field';
import { Component, DestroyRef, OnDestroy, computed, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Router, RouterLink } from '@angular/router';
import { Observable, concat, concatMap, from, last, map, of, switchMap, toArray, catchError, EMPTY, defaultIfEmpty } from 'rxjs';
import { IMAGE_UPLOAD } from '../../core/bakery.config';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProductService } from '../../core/services/product.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { ErrorStateComponent, LoadingComponent } from '../../shared/components/feedback.components';
import { PageHeaderComponent } from '../../shared/components/page-header.component';
import { Category, CustomisationGroup, MAX_PRODUCT_DESCRIPTION, Product, SaveProductRequest } from '../../shared/models/api.models';
import { ImageUrlPipe } from '../../shared/pipes/image-url.pipe';
import { apiErrorMessage, asProblem } from '../../shared/utils/api-error';
import { applyServerErrors, errorMessage, requiredTrimmed } from '../../shared/utils/form-utils';
import { CustomisationEditorComponent } from './customisation-editor.component';
import { StockDialogComponent, StockDialogData } from './stock-dialog.component';

interface PendingImage {
  file: File;
  previewUrl: string;
}

/** Validates an image against the same limits the API enforces; returns an error message or null. */
export function validateImageFile(file: File, existingCount: number): string | null {
  if (!(IMAGE_UPLOAD.allowedTypes as readonly string[]).includes(file.type)) {
    return `${file.name}: only JPEG, PNG or WebP images are allowed.`;
  }
  if (file.size > IMAGE_UPLOAD.maxBytes) {
    return `${file.name}: the image must be ${IMAGE_UPLOAD.maxBytes / (1024 * 1024)} MB or smaller.`;
  }
  if (existingCount >= IMAGE_UPLOAD.maxImages) {
    return `A product can have at most ${IMAGE_UPLOAD.maxImages} images.`;
  }
  return null;
}

@Component({
  selector: 'app-product-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatSlideToggleModule,
    TextFieldModule,
    PageHeaderComponent,
    LoadingComponent,
    ErrorStateComponent,
    CustomisationEditorComponent,
    ImageUrlPipe,
  ],
  template: `
    <app-page-header [title]="isEdit() ? 'Edit product' : 'Add product'" [subtitle]="isEdit() ? product()?.name ?? '' : 'Create a new item for the shop'">
      <a mat-stroked-button routerLink="/admin/products"><mat-icon>arrow_back</mat-icon>Back to products</a>
    </app-page-header>

    @if (loading()) {
      <app-loading label="Loading product…" />
    } @else if (loadError()) {
      <app-error-state [message]="loadError()!" (retry)="load()" />
    } @else {
      @if (formError()) {
        <div class="alert alert-error" role="alert"><mat-icon>error_outline</mat-icon>{{ formError() }}</div>
      }

      <form [formGroup]="form" (ngSubmit)="save()" novalidate class="stack">
        <section class="surface" aria-labelledby="d-h">
          <h3 id="d-h">Product details</h3>
          <div class="form-grid">
            <mat-form-field appearance="outline" class="full">
              <mat-label>Product name</mat-label>
              <input matInput formControlName="name" maxlength="150" />
              @if (form.controls.name.invalid) {
                <mat-error>{{ err(form.controls.name, 'Product name') }}</mat-error>
              }
            </mat-form-field>

            <mat-form-field appearance="outline" class="full description">
              <mat-label>Description</mat-label>
              <textarea
                matInput
                formControlName="description"
                placeholder="Enter detailed product description..."
                cdkTextareaAutosize
                cdkAutosizeMinRows="5"
                cdkAutosizeMaxRows="16"
                aria-describedby="desc-hint"
              ></textarea>
              <mat-hint id="desc-hint">Optional. Shown to customers on the product page.</mat-hint>
              <mat-hint align="end">{{ form.controls.description.value.length }} / {{ maxDescription }}</mat-hint>
              @if (form.controls.description.invalid) {
                <mat-error>{{ err(form.controls.description, 'Description') }}</mat-error>
              }
            </mat-form-field>

            <mat-form-field appearance="outline">
              <mat-label>Category</mat-label>
              <mat-select formControlName="categoryId">
                @for (c of categories(); track c.id) {
                  <mat-option [value]="c.id">{{ c.name }}</mat-option>
                }
              </mat-select>
              @if (form.controls.categoryId.invalid) {
                <mat-error>{{ err(form.controls.categoryId, 'Category') }}</mat-error>
              }
            </mat-form-field>

            <mat-form-field appearance="outline">
              <mat-label>Unit</mat-label>
              <input matInput formControlName="unit" maxlength="30" placeholder="e.g. pack of 12, 250 g, piece" />
              @if (form.controls.unit.invalid) {
                <mat-error>{{ err(form.controls.unit, 'Unit') }}</mat-error>
              }
            </mat-form-field>

            <mat-form-field appearance="outline">
              <mat-label>Price (₹)</mat-label>
              <input matInput type="number" step="0.01" min="0" formControlName="price" />
              @if (form.controls.price.invalid) {
                <mat-error>{{ err(form.controls.price, 'Price') }}</mat-error>
              }
            </mat-form-field>

            <mat-form-field appearance="outline">
              <mat-label>Available quantity</mat-label>
              <input matInput type="number" step="1" min="0" formControlName="availableQuantity" />
              @if (form.controls.availableQuantity.invalid) {
                <mat-error>{{ err(form.controls.availableQuantity, 'Quantity') }}</mat-error>
              }
            </mat-form-field>

            <div class="full">
              <mat-form-field appearance="outline">
                <mat-label>Ingredients</mat-label>
                <mat-chip-grid #grid aria-label="Ingredients">
                  @for (i of ingredients(); track i) {
                    <mat-chip-row (removed)="removeIngredient(i)">
                      {{ i }}
                      <button matChipRemove type="button" [attr.aria-label]="'Remove ' + i"><mat-icon>cancel</mat-icon></button>
                    </mat-chip-row>
                  }
                  <input
                    placeholder="Type an ingredient and press Enter"
                    [matChipInputFor]="grid"
                    [matChipInputSeparatorKeyCodes]="separators"
                    [matChipInputAddOnBlur]="true"
                    (matChipInputTokenEnd)="addIngredient($event.value); $event.chipInput.clear()"
                  />
                </mat-chip-grid>
                <mat-hint>Up to 50 ingredients.</mat-hint>
              </mat-form-field>
            </div>

            <div class="toggles full">
              <mat-slide-toggle formControlName="isAvailable">Available for sale</mat-slide-toggle>
              <mat-slide-toggle formControlName="allowSpecialInstructions">Allow customers to add special instructions</mat-slide-toggle>
            </div>
          </div>
        </section>

        <section class="surface" aria-labelledby="i-h">
          <h3 id="i-h">Product images</h3>
          <p class="muted">JPEG, PNG or WebP, up to 2 MB each, maximum {{ maxImages }} images.</p>
          <div class="images">
            @for (img of serverImages(); track img.id) {
              <figure>
                <img [src]="img.url | imageUrl" alt="Product image" />
                @if (img.isPrimary) {
                  <span class="primary">Main</span>
                }
                <button mat-icon-button type="button" class="remove" [disabled]="uploading()" aria-label="Delete image" (click)="deleteServerImage(img.id)">
                  <mat-icon>delete</mat-icon>
                </button>
              </figure>
            }
            @for (p of pending(); track p.previewUrl; let i = $index) {
              <figure>
                <img [src]="p.previewUrl" alt="Image preview" />
                <span class="primary queued">{{ i === 0 && serverImages().length === 0 ? 'Main (on save)' : 'On save' }}</span>
                <button mat-icon-button type="button" class="remove" aria-label="Remove image" (click)="removePending(i)">
                  <mat-icon>close</mat-icon>
                </button>
              </figure>
            }
            @if (imageCount() < maxImages) {
              <label class="upload" [class.disabled]="uploading()">
                <mat-icon>add_photo_alternate</mat-icon>
                <span>Upload image</span>
                <input type="file" accept="image/jpeg,image/png,image/webp" multiple class="visually-hidden" [disabled]="uploading()" (change)="onFiles($event)" />
              </label>
            }
          </div>
          @if (uploading()) {
            <p class="muted"><mat-spinner [diameter]="16" class="inline-spinner" /> Uploading…</p>
          }
          @if (imageError()) {
            <p class="err" role="alert">{{ imageError() }}</p>
          }
        </section>

        <section class="surface" aria-labelledby="c-h">
          <h3 id="c-h">Customisation options</h3>
          <app-customisation-editor [productId]="product()?.id ?? null" [(groups)]="groups" />
        </section>

        <div class="actions">
          @if (isEdit() && product(); as p) {
            <button mat-stroked-button type="button" (click)="openStock(p)"><mat-icon>inventory</mat-icon>Update stock</button>
          }
          <span class="spacer"></span>
          <a mat-button routerLink="/admin/products">Cancel</a>
          <button mat-flat-button type="submit" [disabled]="saving()">
            @if (saving()) {
              <mat-spinner [diameter]="20" />
            } @else {
              {{ isEdit() ? 'Save changes' : 'Create product' }}
            }
          </button>
        </div>
      </form>
    }
  `,
  styles: `
    .toggles {
      display: flex;
      gap: 2rem;
      flex-wrap: wrap;
      margin-bottom: 0.5rem;
    }
    .images {
      display: flex;
      gap: 1rem;
      flex-wrap: wrap;
    }
    figure {
      position: relative;
      margin: 0;
      width: 140px;
      height: 140px;
      border-radius: 12px;
      overflow: hidden;
      border: 1px solid var(--bk-border);
      img {
        width: 100%;
        height: 100%;
        object-fit: cover;
        display: block;
      }
    }
    .primary {
      position: absolute;
      left: 6px;
      bottom: 6px;
      background: var(--bk-choc);
      color: #fffaf1;
      border-radius: 999px;
      padding: 0 0.6rem;
      font-size: 0.7rem;
      &.queued {
        background: var(--bk-caramel);
      }
    }
    .remove {
      position: absolute;
      top: 2px;
      right: 2px;
      background: rgba(255, 255, 255, 0.9);
    }
    .upload {
      width: 140px;
      height: 140px;
      border: 2px dashed var(--bk-caramel);
      border-radius: 12px;
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: 0.3rem;
      cursor: pointer;
      color: var(--bk-choc);
      &:hover,
      &:focus-within {
        background: var(--bk-cream-deep);
      }
      &.disabled {
        opacity: 0.5;
        pointer-events: none;
      }
    }
    .err {
      color: var(--bk-danger);
    }
    .inline-spinner {
      display: inline-block;
      vertical-align: middle;
    }
    .actions {
      display: flex;
      gap: 0.75rem;
      align-items: center;
      flex-wrap: wrap;
      position: sticky;
      bottom: 0;
      background: #fbf3e4;
      padding: 0.75rem 0;
    }
    .alert {
      margin-bottom: 1rem;
    }
  `,
})
export class ProductFormComponent implements OnDestroy {
  private readonly fb = inject(FormBuilder);
  private readonly admin = inject(AdminService);
  private readonly products = inject(ProductService);
  private readonly notifier = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  /** Bound from `:id` on the edit route; absent when creating. */
  readonly id = input<string | undefined>(undefined);

  protected readonly err = errorMessage;
  protected readonly maxImages = IMAGE_UPLOAD.maxImages;
  protected readonly maxDescription = MAX_PRODUCT_DESCRIPTION;
  protected readonly separators = [13, 188];

  protected readonly categories = signal<Category[]>([]);
  protected readonly product = signal<Product | null>(null);
  protected readonly ingredients = signal<string[]>([]);
  protected readonly groups = signal<CustomisationGroup[]>([]);
  protected readonly pending = signal<PendingImage[]>([]);
  protected readonly serverImages = computed(() => this.product()?.images ?? []);
  protected readonly imageCount = computed(() => this.serverImages().length + this.pending().length);
  protected readonly isEdit = computed(() => this.id() !== undefined);

  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly uploading = signal(false);
  protected readonly formError = signal('');
  protected readonly imageError = signal('');

  protected readonly form = this.fb.nonNullable.group({
    name: ['', [...requiredTrimmed, Validators.maxLength(150)]],
    description: ['', [Validators.maxLength(MAX_PRODUCT_DESCRIPTION)]],
    categoryId: new FormControl<number | null>(null, [Validators.required]),
    price: new FormControl<number | null>(null, [Validators.required, Validators.min(0.01), Validators.max(1_000_000)]),
    availableQuantity: new FormControl<number | null>(0, [Validators.required, Validators.min(0), Validators.max(100_000)]),
    unit: ['', [...requiredTrimmed, Validators.maxLength(30)]],
    isAvailable: [true],
    allowSpecialInstructions: [false],
  });

  constructor() {
    effect(() => {
      this.id();
      this.load();
    });
  }

  ngOnDestroy(): void {
    this.pending().forEach((p) => URL.revokeObjectURL(p.previewUrl));
  }

  protected load(): void {
    this.loading.set(true);
    this.loadError.set(null);
    const id = this.id();
    const product$ = id === undefined ? of(null) : this.products.get(Number(id));
    this.products
      .categories()
      .pipe(
        switchMap((categories) => {
          this.categories.set(categories);
          return product$;
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (product) => {
          if (product) this.applyProduct(product);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.loadError.set(apiErrorMessage(e, 'We could not load this product.'));
        },
      });
  }

  protected addIngredient(raw: string): void {
    const value = raw.trim();
    if (!value) return;
    if (value.length > 100) {
      this.notifier.error('An ingredient can be at most 100 characters.');
      return;
    }
    if (this.ingredients().length >= 50) {
      this.notifier.error('A product can have at most 50 ingredients.');
      return;
    }
    if (!this.ingredients().some((i) => i.toLowerCase() === value.toLowerCase())) {
      this.ingredients.update((list) => [...list, value]);
    }
  }

  protected removeIngredient(value: string): void {
    this.ingredients.update((list) => list.filter((i) => i !== value));
  }

  protected onFiles(event: Event): void {
    const input = event.target as HTMLInputElement;
    const files = Array.from(input.files ?? []);
    input.value = '';
    this.imageError.set('');
    const accepted: File[] = [];
    for (const file of files) {
      const problem = validateImageFile(file, this.imageCount() + accepted.length);
      if (problem) {
        this.imageError.set(problem);
        break;
      }
      accepted.push(file);
    }
    if (!accepted.length) return;

    const productId = this.product()?.id;
    if (productId === undefined) {
      this.pending.update((list) => [...list, ...accepted.map((file) => ({ file, previewUrl: URL.createObjectURL(file) }))]);
      return;
    }
    this.uploadMany(productId, accepted)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (product) => {
          if (product) this.product.set(product);
        },
      });
  }

  protected removePending(index: number): void {
    const removed = this.pending()[index];
    if (removed) URL.revokeObjectURL(removed.previewUrl);
    this.pending.update((list) => list.filter((_, i) => i !== index));
  }

  protected deleteServerImage(imageId: number): void {
    const productId = this.product()?.id;
    if (productId === undefined) return;
    this.confirm
      .confirm({ title: 'Delete this image?', message: 'The image will be removed from the product.', confirmLabel: 'Delete', destructive: true })
      .pipe(
        switchMap((ok) => (ok ? this.admin.deleteImage(productId, imageId) : EMPTY)),
        switchMap(() => this.products.get(productId)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (product) => {
          this.product.set(product);
          this.notifier.success('Image deleted.');
        },
        error: (e: unknown) => this.notifier.error(apiErrorMessage(e, 'Could not delete the image.')),
      });
  }

  protected openStock(product: Product): void {
    const data: StockDialogData = {
      productId: product.id,
      name: product.name,
      unit: product.unit,
      availableQuantity: product.availableQuantity,
    };
    this.dialog
      .open<StockDialogComponent, StockDialogData, Product>(StockDialogComponent, { data })
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((updated) => {
        if (updated) {
          this.product.set(updated);
          this.form.patchValue({ availableQuantity: updated.availableQuantity, isAvailable: updated.isAvailable });
        }
      });
  }

  protected save(): void {
    this.formError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please fix the highlighted fields.');
      return;
    }
    const v = this.form.getRawValue();
    const request: SaveProductRequest = {
      name: v.name.trim(),
      description: v.description.trim(),
      categoryId: v.categoryId!,
      price: Math.round((v.price ?? 0) * 100) / 100,
      availableQuantity: Math.trunc(v.availableQuantity ?? 0),
      unit: v.unit.trim(),
      isAvailable: v.isAvailable,
      allowSpecialInstructions: v.allowSpecialInstructions,
      ingredients: this.ingredients(),
    };

    this.saving.set(true);
    const existing = this.product();
    const save$ = existing ? this.admin.updateProduct(existing.id, request) : this.admin.createProduct(request);
    save$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (saved) => {
        if (existing) {
          this.saving.set(false);
          this.product.set(saved);
          this.notifier.success('Product updated.');
          void this.router.navigate(['/admin/products']);
        } else {
          this.persistDrafts(saved);
        }
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const unmatched = applyServerErrors(this.form, asProblem(e));
        this.formError.set(unmatched.length ? unmatched.join(' ') : asProblem(e)?.errors ? 'Please fix the highlighted fields.' : apiErrorMessage(e, 'Could not save the product.'));
      },
    });
  }

  /** After creating a product, uploads queued images and creates drafted customisation groups. */
  private persistDrafts(created: Product): void {
    const files = this.pending().map((p) => p.file);
    const drafts = this.groups();
    const failures: string[] = [];

    const uploads$ = from(files).pipe(
      concatUpload(this.admin, created.id, failures),
      defaultIfEmpty(null),
      last(),
    );
    const groups$ = from(drafts).pipe(
      concatGroups(this.admin, created.id, failures),
      defaultIfEmpty(null),
      last(),
    );

    concat(uploads$, groups$)
      .pipe(toArray(), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.saving.set(false);
        if (failures.length) {
          this.notifier.error(`Product created, but some items failed: ${failures.join(' ')} You can retry from the edit page.`);
          void this.router.navigate(['/admin/products', created.id, 'edit']);
        } else {
          this.notifier.success('Product created.');
          void this.router.navigate(['/admin/products']);
        }
      });
  }

  private uploadMany(productId: number, files: File[]) {
    this.uploading.set(true);
    const failures: string[] = [];
    return from(files).pipe(
      concatUpload(this.admin, productId, failures, this.serverImages().length === 0),
      defaultIfEmpty(null),
      last(),
      switchMap(() => {
        this.uploading.set(false);
        if (failures.length) this.imageError.set(failures.join(' '));
        else this.notifier.success('Image uploaded.');
        return this.products.get(productId);
      }),
      catchError((e: unknown) => {
        this.uploading.set(false);
        this.imageError.set(apiErrorMessage(e, 'Could not upload the image.'));
        return of(null);
      }),
    );
  }

  private applyProduct(product: Product): void {
    this.product.set(product);
    this.ingredients.set([...product.ingredients]);
    this.groups.set(product.customisationGroups);
    this.form.reset({
      name: product.name,
      description: product.description ?? '',
      categoryId: product.categoryId,
      price: product.price,
      availableQuantity: product.availableQuantity,
      unit: product.unit,
      isAvailable: product.isAvailable,
      allowSpecialInstructions: product.allowSpecialInstructions,
    });
  }
}

function concatUpload(admin: AdminService, productId: number, failures: string[], firstIsPrimary = true) {
  return (source: Observable<File>) =>
    source.pipe(
      concatMap((file, index) =>
        admin.uploadImage(productId, file, firstIsPrimary && index === 0).pipe(
          map(() => true),
          catchError((e: unknown) => {
            failures.push(`${file.name}: ${apiErrorMessage(e, 'upload failed.')}`);
            return of(false);
          }),
        ),
      ),
    );
}

function concatGroups(admin: AdminService, productId: number, failures: string[]) {
  return (source: Observable<CustomisationGroup>) =>
    source.pipe(
      concatMap((group) =>
        admin
          .createGroup(productId, {
            name: group.name,
            isRequired: group.isRequired,
            sortOrder: group.sortOrder,
            options: group.options.filter((o) => o.isActive).map((o) => ({ name: o.name, sortOrder: o.sortOrder })),
          })
          .pipe(
            map(() => true),
            catchError((e: unknown) => {
              failures.push(`${group.name}: ${apiErrorMessage(e, 'could not be saved.')}`);
              return of(false);
            }),
          ),
      ),
    );
}
