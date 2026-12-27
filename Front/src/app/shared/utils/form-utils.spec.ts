import { FormControl, FormGroup } from '@angular/forms';
import {
  applyServerErrors,
  errorMessage,
  indianMobileValidator,
  matchFieldsValidator,
  passwordStrengthValidator,
  pincodeValidator,
} from './form-utils';

describe('form validators', () => {
  describe('indianMobileValidator', () => {
    const validate = (value: string) => indianMobileValidator()(new FormControl(value));

    it('accepts 10-digit numbers starting 6-9, with optional prefixes', () => {
      for (const ok of ['9876543210', '6000000000', '+919876543210', '919876543210', '09876543210', '98765 43210']) {
        expect(validate(ok)).withContext(ok).toBeNull();
      }
    });

    it('rejects short numbers and numbers starting below 6', () => {
      for (const bad of ['12345', '5876543210', '98765432100', 'abcdefghij']) {
        expect(validate(bad)).withContext(bad).toEqual({ indianMobile: true });
      }
    });
  });

  describe('passwordStrengthValidator', () => {
    const validate = (value: string) => passwordStrengthValidator()(new FormControl(value));

    it('accepts a strong password', () => {
      expect(validate('Str0ng!Pass')).toBeNull();
    });

    it('reports each missing requirement', () => {
      expect(validate('abc')).toEqual(
        jasmine.objectContaining({ minlength: jasmine.anything(), uppercase: true, digit: true, special: true }),
      );
      expect(validate('abcdefgh1!')).toEqual({ uppercase: true });
    });
  });

  describe('pincodeValidator', () => {
    it('requires 6 digits not starting with 0', () => {
      expect(pincodeValidator()(new FormControl('560001'))).toBeNull();
      expect(pincodeValidator()(new FormControl('060001'))).toEqual({ pincode: true });
      expect(pincodeValidator()(new FormControl('5600'))).toEqual({ pincode: true });
    });
  });

  describe('matchFieldsValidator', () => {
    it('flags mismatch on the confirm control and clears it when equal', () => {
      const form = new FormGroup(
        { password: new FormControl('Abcdef1!'), confirm: new FormControl('') },
        { validators: [matchFieldsValidator('password', 'confirm')] },
      );
      form.controls.confirm.setValue('different');
      expect(form.controls.confirm.hasError('mismatch')).toBeTrue();
      form.controls.confirm.setValue('Abcdef1!');
      expect(form.controls.confirm.hasError('mismatch')).toBeFalse();
    });
  });

  describe('errorMessage', () => {
    it('prefers backend (server) messages and falls back to readable text', () => {
      const control = new FormControl('x');
      control.setErrors({ server: 'Email is already registered.' });
      expect(errorMessage(control, 'Email')).toBe('Email is already registered.');
      control.setErrors({ required: true });
      expect(errorMessage(control, 'Email')).toBe('Email is required.');
      control.setErrors({ mismatch: true });
      expect(errorMessage(control)).toBe('Passwords do not match.');
      expect(errorMessage(new FormControl('ok'))).toBe('');
    });
  });

  describe('applyServerErrors', () => {
    it('maps field errors case-insensitively and returns unmatched messages', () => {
      const form = new FormGroup({ email: new FormControl(''), mobileNumber: new FormControl('') });
      const unmatched = applyServerErrors(form, {
        errors: { Email: ['Email already in use.'], mobileNumber: ['Bad mobile.'], other: ['General failure.'] },
      });
      expect(form.controls.email.errors).toEqual({ server: 'Email already in use.' });
      expect(form.controls.mobileNumber.hasError('server')).toBeTrue();
      expect(unmatched).toEqual(['General failure.']);
    });
  });
});
