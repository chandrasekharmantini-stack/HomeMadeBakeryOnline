import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AddressService } from '../../core/services/address.service';
import { NotificationService } from '../../core/services/notification.service';
import { ConfirmService } from '../../shared/components/confirm-dialog.component';
import { all, setValue, settle, submit, text } from '../../testing/dom';
import { address } from '../../testing/factories';
import { AddressFormComponent } from './address-form.component';
import { AddressesComponent } from './addresses.component';

describe('AddressesComponent', () => {
  let fixture: ComponentFixture<AddressesComponent>;
  let service: jasmine.SpyObj<AddressService>;
  let dialog: { open: jasmine.Spy };
  let notifier: jasmine.SpyObj<NotificationService>;
  let confirm: { confirm: jasmine.Spy };

  const list = [address({ id: 1, isDefault: true }), address({ id: 2, addressLine1: '5 Park Street', city: 'Mysuru', isDefault: false, addressType: 'Work' })];

  async function open(addresses = list) {
    service.list.and.returnValue(of(addresses));
    fixture = TestBed.createComponent(AddressesComponent);
    await settle(fixture);
  }

  beforeEach(() => {
    service = jasmine.createSpyObj('AddressService', ['list', 'setDefault', 'delete']);
    dialog = { open: jasmine.createSpy('open').and.returnValue({ afterClosed: () => of(undefined) }) };
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    confirm = { confirm: jasmine.createSpy('confirm').and.returnValue(of(true)) };
    TestBed.configureTestingModule({
      imports: [AddressesComponent],
      providers: [
        provideRouter([]),
        { provide: AddressService, useValue: service },
        { provide: MatDialog, useValue: dialog },
        { provide: NotificationService, useValue: notifier },
        { provide: ConfirmService, useValue: confirm },
      ],
    });
  });

  it('lists saved addresses and marks the default', async () => {
    await open();
    const content = text(fixture);
    expect(content).toContain('12 MG Road');
    expect(content).toContain('5 Park Street');
    expect(content).toContain('Landmark: Near park');
    expect(all(fixture, '.badge').map((b) => b.textContent?.trim())).toEqual(['Default']);
  });

  it('shows an empty state without addresses', async () => {
    await open([]);
    expect(text(fixture)).toContain('No saved addresses');
  });

  it('opens the dialog to add and to edit an address', async () => {
    await open();
    (all(fixture, 'button').find((b) => b.textContent?.includes('Add address')) as HTMLButtonElement).click();
    expect(dialog.open.calls.mostRecent().args[1].data).toEqual({ address: null, isFirst: false });

    (fixture.nativeElement.querySelector('button[aria-label="Edit address"]') as HTMLButtonElement).click();
    expect(dialog.open.calls.mostRecent().args[1].data.address.id).toBe(1);
  });

  it('sets a default address', async () => {
    service.setDefault.and.returnValue(of(address({ id: 2, isDefault: true })));
    await open();
    (all(fixture, 'button').find((b) => b.textContent?.includes('Set as default')) as HTMLButtonElement).click();
    expect(service.setDefault).toHaveBeenCalledWith(2);
    expect(notifier.success).toHaveBeenCalledWith('Default address updated.');
  });

  it('deletes an address after confirmation and reloads', async () => {
    service.delete.and.returnValue(of(undefined));
    await open();
    (fixture.nativeElement.querySelectorAll('button[aria-label="Delete address"]')[1] as HTMLButtonElement).click();
    expect(confirm.confirm).toHaveBeenCalled();
    expect(service.delete).toHaveBeenCalledWith(2);
    expect(service.list).toHaveBeenCalledTimes(2);
  });

  it('reports delete failures', async () => {
    service.delete.and.returnValue(throwError(() => new HttpErrorResponse({ status: 404, error: { detail: 'Address not found.' } })));
    await open();
    (fixture.nativeElement.querySelector('button[aria-label="Delete address"]') as HTMLButtonElement).click();
    expect(notifier.error).toHaveBeenCalledWith('Address not found.');
  });

  it('disables adding once the 10 address limit is reached', async () => {
    await open(Array.from({ length: 10 }, (_, i) => address({ id: i + 1, isDefault: i === 0 })));
    expect((all(fixture, 'button').find((b) => b.textContent?.includes('Add address')) as HTMLButtonElement).disabled).toBeTrue();
  });
});

describe('AddressFormComponent', () => {
  let fixture: ComponentFixture<AddressFormComponent>;
  let service: jasmine.SpyObj<AddressService>;
  let notifier: jasmine.SpyObj<NotificationService>;

  const fill = (pincode = '560001') => {
    setValue(fixture, 'input[formControlName="addressLine1"]', ' 12 MG Road ');
    setValue(fixture, 'input[formControlName="city"]', 'Bengaluru');
    setValue(fixture, 'input[formControlName="pincode"]', pincode);
    fixture.componentInstance['form'].controls.state.setValue('Karnataka');
  };

  beforeEach(async () => {
    service = jasmine.createSpyObj('AddressService', ['create', 'update']);
    notifier = jasmine.createSpyObj('NotificationService', ['success', 'error', 'info']);
    await TestBed.configureTestingModule({
      imports: [AddressFormComponent],
      providers: [{ provide: AddressService, useValue: service }, { provide: NotificationService, useValue: notifier }],
    }).compileComponents();
    fixture = TestBed.createComponent(AddressFormComponent);
    await settle(fixture);
  });

  it('validates required fields and pincode format', async () => {
    submit(fixture);
    await settle(fixture);
    expect(service.create).not.toHaveBeenCalled();
    expect(text(fixture)).toContain('Address line 1 is required.');
    expect(text(fixture)).toContain('City is required.');

    fill('012345');
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('valid 6-digit pincode');
    expect(service.create).not.toHaveBeenCalled();
  });

  it('creates an address with trimmed values and emits it', async () => {
    const saved = address({ id: 9 });
    service.create.and.returnValue(of(saved));
    const emitted: unknown[] = [];
    fixture.componentInstance.saved.subscribe((a) => emitted.push(a));

    fill();
    submit(fixture);
    await settle(fixture);

    expect(service.create).toHaveBeenCalledWith({
      addressLine1: '12 MG Road',
      addressLine2: null,
      city: 'Bengaluru',
      state: 'Karnataka',
      pincode: '560001',
      landmark: null,
      addressType: 'Home',
      isDefault: false,
    });
    expect(emitted).toEqual([saved]);
  });

  it('updates when editing an existing address', async () => {
    service.update.and.returnValue(of(address()));
    fixture.componentRef.setInput('address', address({ id: 4, addressLine2: 'Flat 2' }));
    await settle(fixture);
    submit(fixture);
    await settle(fixture);
    expect(service.update).toHaveBeenCalledWith(4, jasmine.objectContaining({ addressLine1: '12 MG Road', addressLine2: 'Flat 2', isDefault: true }));
  });

  it('shows backend validation messages on the fields', async () => {
    service.create.and.returnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { errors: { pincode: ['Pincode must be a valid 6-digit Indian pincode.'] } } })));
    fill();
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('Pincode must be a valid 6-digit Indian pincode.');
  });

  it('surfaces the address limit error', async () => {
    service.create.and.returnValue(throwError(() => new HttpErrorResponse({ status: 422, error: { detail: 'You can save at most 10 addresses.' } })));
    fill();
    submit(fixture);
    await settle(fixture);
    expect(text(fixture)).toContain('You can save at most 10 addresses.');
  });
});
