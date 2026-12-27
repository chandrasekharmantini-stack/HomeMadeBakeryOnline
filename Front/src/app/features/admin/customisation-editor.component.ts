import { Component, DestroyRef, inject, input, model, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Observable } from 'rxjs';
import { AdminService } from '../../core/services/admin.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { CustomisationGroup } from '../../shared/models/api.models';
import { apiErrorMessage } from '../../shared/utils/api-error';
import { errorMessage, requiredTrimmed } from '../../shared/utils/form-utils';

interface Preset {
  name: string;
  options: string[];
}

export const CUSTOMISATION_PRESETS: Preset[] = [
  { name: 'Sugar level', options: ['Regular Sugar', 'Less Sugar', 'Sugar-Free'] },
  { name: 'Salt level', options: ['Regular Salt', 'Less Salt'] },
];

/**
 * Configures which customisation groups/options a product offers. With a productId every change is
 * saved immediately through the API; without one (new product) changes stay local drafts that the
 * parent persists after the product has been created.
 */
@Component({
  selector: 'app-customisation-editor',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatSlideToggleModule,
  ],
  template: `
    <p class="muted">
      Only the options you add here are shown to customers for this product (for example a salty biscuit can offer "Salt level" and no
      sugar options).
    </p>

    @if (groups().length === 0) {
      <p class="empty">No customisation options yet.</p>
    }

    @for (g of groups(); track g.id) {
      <div class="group">
        <div class="group-head">
          <strong>{{ g.name }}</strong>
          <span class="spacer"></span>
          <mat-slide-toggle [checked]="g.isRequired" [disabled]="busy()" (change)="toggleRequired(g)">Required</mat-slide-toggle>
          <button mat-icon-button type="button" [disabled]="busy()" [attr.aria-label]="'Remove group ' + g.name" (click)="removeGroup(g)">
            <mat-icon>delete_outline</mat-icon>
          </button>
        </div>
        <ul class="options">
          @for (o of g.options; track o.id) {
            <li [class.inactive]="!o.isActive">
              <span>{{ o.name }}</span>
              <button
                mat-icon-button
                type="button"
                [disabled]="busy()"
                [attr.aria-label]="(o.isActive ? 'Hide ' : 'Show ') + o.name"
                (click)="toggleOption(g, o.id)"
              >
                <mat-icon>{{ o.isActive ? 'visibility' : 'visibility_off' }}</mat-icon>
              </button>
              <button mat-icon-button type="button" [disabled]="busy()" [attr.aria-label]="'Remove ' + o.name" (click)="removeOption(g, o.id)">
                <mat-icon>close</mat-icon>
              </button>
            </li>
          }
        </ul>
        <div class="add-option">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>Add option to {{ g.name }}</mat-label>
            <input matInput #opt maxlength="100" (keydown.enter)="$event.preventDefault(); addOption(g, opt)" />
          </mat-form-field>
          <button mat-stroked-button type="button" [disabled]="busy()" (click)="addOption(g, opt)">Add</button>
        </div>
      </div>
    }

    <div class="new-group">
      <h4>Add a customisation group</h4>
      <div class="presets">
        @for (p of presets; track p.name) {
          <button mat-stroked-button type="button" [disabled]="busy() || hasGroup(p.name)" (click)="addGroup(p.name, true, p.options)">
            <mat-icon>add</mat-icon>{{ p.name }} ({{ p.options.length }} options)
          </button>
        }
      </div>
      <div class="custom">
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>Custom group name</mat-label>
          <input matInput [formControl]="newName" maxlength="100" (keydown.enter)="$event.preventDefault(); addCustomGroup()" />
          @if (newName.touched && newName.invalid) {
            <mat-error>{{ err(newName, 'Group name') }}</mat-error>
          }
        </mat-form-field>
        <mat-checkbox [formControl]="newRequired">Required</mat-checkbox>
        <button mat-stroked-button type="button" [disabled]="busy()" (click)="addCustomGroup()">Add group</button>
      </div>
    </div>
  `,
  styles: `
    .empty {
      padding: 1rem;
      text-align: center;
      border: 1px dashed var(--bk-border);
      border-radius: 12px;
    }
    .group {
      border: 1px solid var(--bk-border);
      border-radius: 12px;
      padding: 0.75rem 1rem;
      margin-bottom: 1rem;
      background: #fffdf8;
    }
    .group-head {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    .options {
      list-style: none;
      margin: 0.5rem 0;
      padding: 0;
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      li {
        display: inline-flex;
        align-items: center;
        gap: 0.1rem;
        padding: 0 0 0 0.9rem;
        border-radius: 999px;
        background: var(--bk-cream-deep);
        &.inactive span {
          text-decoration: line-through;
          opacity: 0.6;
        }
      }
    }
    .add-option,
    .custom {
      display: flex;
      gap: 0.75rem;
      align-items: center;
      flex-wrap: wrap;
      mat-form-field {
        flex: 1;
        min-width: 200px;
      }
    }
    .presets {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      margin-bottom: 0.75rem;
    }
    h4 {
      margin: 1rem 0 0.5rem;
    }
  `,
})
export class CustomisationEditorComponent {
  private readonly admin = inject(AdminService);
  private readonly notifier = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly destroyRef = inject(DestroyRef);

  /** Null while the product has not been created yet. */
  readonly productId = input<number | null>(null);
  readonly groups = model<CustomisationGroup[]>([]);

  protected readonly err = errorMessage;
  protected readonly presets = CUSTOMISATION_PRESETS;
  protected readonly busy = signal(false);
  protected readonly newName = new FormControl('', { nonNullable: true, validators: [...requiredTrimmed, Validators.maxLength(100)] });
  protected readonly newRequired = new FormControl(false, { nonNullable: true });
  private draftId = 0;

  protected hasGroup(name: string): boolean {
    return this.groups().some((g) => g.name.toLowerCase() === name.toLowerCase());
  }

  protected addCustomGroup(): void {
    this.newName.markAsTouched();
    if (this.newName.invalid) return;
    const name = this.newName.value.trim();
    if (this.hasGroup(name)) {
      this.notifier.error(`A group named "${name}" already exists.`);
      return;
    }
    this.addGroup(name, this.newRequired.value, []);
    this.newName.reset('');
    this.newRequired.reset(false);
  }

  protected addGroup(name: string, isRequired: boolean, optionNames: string[]): void {
    const sortOrder = this.groups().length + 1;
    const options = optionNames.map((n, i) => ({ name: n, sortOrder: i + 1 }));
    const id = this.productId();
    if (id === null) {
      const draft: CustomisationGroup = {
        id: --this.draftId,
        name,
        isRequired,
        sortOrder,
        options: options.map((o) => ({ id: --this.draftId, name: o.name, sortOrder: o.sortOrder, isActive: true })),
      };
      this.groups.update((list) => [...list, draft]);
      return;
    }
    this.run(this.admin.createGroup(id, { name, isRequired, sortOrder, options }), (created) =>
      this.groups.update((list) => [...list, created]),
    );
  }

  protected removeGroup(group: CustomisationGroup): void {
    this.confirm
      .confirm({ title: `Remove "${group.name}"?`, message: 'Customers will no longer see this group for the product.', confirmLabel: 'Remove', destructive: true })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((ok) => {
        if (!ok) return;
        const id = this.productId();
        if (id === null) {
          this.groups.update((list) => list.filter((g) => g.id !== group.id));
          return;
        }
        this.run(this.admin.deleteGroup(id, group.id), () => this.groups.update((list) => list.filter((g) => g.id !== group.id)));
      });
  }

  protected toggleRequired(group: CustomisationGroup): void {
    const id = this.productId();
    if (id === null) {
      this.replace({ ...group, isRequired: !group.isRequired });
      return;
    }
    this.run(this.admin.updateGroup(id, group.id, { name: group.name, isRequired: !group.isRequired, sortOrder: group.sortOrder }), (updated) =>
      this.replace(updated),
    );
  }

  protected addOption(group: CustomisationGroup, input: HTMLInputElement): void {
    const name = input.value.trim();
    if (!name) return;
    if (group.options.some((o) => o.name.toLowerCase() === name.toLowerCase())) {
      this.notifier.error(`"${name}" already exists in ${group.name}.`);
      return;
    }
    const sortOrder = group.options.length + 1;
    const id = this.productId();
    if (id === null) {
      this.replace({ ...group, options: [...group.options, { id: --this.draftId, name, sortOrder, isActive: true }] });
      input.value = '';
      return;
    }
    this.run(this.admin.createOption(id, group.id, { name, sortOrder }), (updated) => {
      this.replace(updated);
      input.value = '';
    });
  }

  protected toggleOption(group: CustomisationGroup, optionId: number): void {
    const option = group.options.find((o) => o.id === optionId);
    if (!option) return;
    const id = this.productId();
    if (id === null) {
      this.replace({ ...group, options: group.options.map((o) => (o.id === optionId ? { ...o, isActive: !o.isActive } : o)) });
      return;
    }
    this.run(
      this.admin.updateOption(id, group.id, optionId, { name: option.name, sortOrder: option.sortOrder, isActive: !option.isActive }),
      (updated) => this.replace(updated),
    );
  }

  protected removeOption(group: CustomisationGroup, optionId: number): void {
    const id = this.productId();
    if (id === null) {
      this.replace({ ...group, options: group.options.filter((o) => o.id !== optionId) });
      return;
    }
    this.run(this.admin.deleteOption(id, group.id, optionId), () =>
      this.replace({ ...group, options: group.options.filter((o) => o.id !== optionId) }),
    );
  }

  private replace(updated: CustomisationGroup): void {
    this.groups.update((list) => list.map((g) => (g.id === updated.id ? updated : g)));
  }

  private run<T>(request: Observable<T>, onSuccess: (value: T) => void): void {
    this.busy.set(true);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => {
        this.busy.set(false);
        onSuccess(value);
      },
      error: (e: unknown) => {
        this.busy.set(false);
        this.notifier.error(apiErrorMessage(e, 'Could not save the customisation change.'));
      },
    });
  }
}
