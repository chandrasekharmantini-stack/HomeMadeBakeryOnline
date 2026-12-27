import { AbstractControl, FormGroup, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { ApiProblem } from '../models/api.models';

/** Indian mobile: 10 digits starting 6-9, optional +91 / 91 / 0 prefix (same rule as the API). */
export const INDIAN_MOBILE_PATTERN = /^(?:\+91|91|0)?[6-9]\d{9}$/;
export const PINCODE_PATTERN = /^[1-9]\d{5}$/;

export function indianMobileValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = String(control.value ?? '').replace(/[\s-]/g, '');
    if (!value) return null;
    return INDIAN_MOBILE_PATTERN.test(value) ? null : { indianMobile: true };
  };
}

export function pincodeValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = String(control.value ?? '').trim();
    if (!value) return null;
    return PINCODE_PATTERN.test(value) ? null : { pincode: true };
  };
}

/** Mirrors the Identity password policy: >= 8 chars with upper, lower, digit and special character. */
export function passwordStrengthValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = String(control.value ?? '');
    if (!value) return null;
    const errors: ValidationErrors = {};
    if (value.length < 8) errors['minlength'] = { requiredLength: 8, actualLength: value.length };
    if (!/[A-Z]/.test(value)) errors['uppercase'] = true;
    if (!/[a-z]/.test(value)) errors['lowercase'] = true;
    if (!/\d/.test(value)) errors['digit'] = true;
    if (!/[^a-zA-Z0-9]/.test(value)) errors['special'] = true;
    return Object.keys(errors).length ? errors : null;
  };
}

/** Group validator: flags `mismatch` on the confirm control when the two values differ. */
export function matchFieldsValidator(field: string, confirmField: string): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const source = group.get(field);
    const confirm = group.get(confirmField);
    if (!source || !confirm) return null;
    const mismatch = !!confirm.value && source.value !== confirm.value;
    const existing = confirm.errors ?? {};
    if (mismatch) {
      confirm.setErrors({ ...existing, mismatch: true });
    } else if ('mismatch' in existing) {
      const { mismatch: _removed, ...rest } = existing;
      confirm.setErrors(Object.keys(rest).length ? rest : null);
    }
    return null;
  };
}

export const noWhitespaceOnly: ValidatorFn = (control) =>
  typeof control.value === 'string' && control.value.length > 0 && control.value.trim().length === 0
    ? { required: true }
    : null;

export const requiredTrimmed = [Validators.required, noWhitespaceOnly];

/** Human readable message for the first failing validator of a control. */
export function errorMessage(control: AbstractControl | null, label = 'This field'): string {
  const errors = control?.errors;
  if (!errors) return '';
  if (errors['server']) return String(errors['server']);
  if (errors['required']) return `${label} is required.`;
  if (errors['email']) return 'Enter a valid email address.';
  if (errors['indianMobile']) return 'Enter a valid 10-digit Indian mobile number starting with 6-9.';
  if (errors['pincode']) return 'Enter a valid 6-digit pincode (cannot start with 0).';
  if (errors['minlength']) return `${label} must be at least ${errors['minlength'].requiredLength} characters.`;
  if (errors['maxlength']) return `${label} must be at most ${errors['maxlength'].requiredLength} characters.`;
  if (errors['uppercase']) return 'Include at least one uppercase letter.';
  if (errors['lowercase']) return 'Include at least one lowercase letter.';
  if (errors['digit']) return 'Include at least one digit.';
  if (errors['special']) return 'Include at least one special character.';
  if (errors['mismatch']) return 'Passwords do not match.';
  if (errors['min']) return `${label} must be at least ${errors['min'].min}.`;
  if (errors['max']) return `${label} must be at most ${errors['max'].max}.`;
  if (errors['pattern']) return `${label} is not in a valid format.`;
  return `${label} is invalid.`;
}

/**
 * Copies backend validation messages (`errors: { fieldName: [..] }`) onto matching form controls.
 * Returns the messages that did not match any control so the caller can show them in a banner.
 */
export function applyServerErrors(form: FormGroup, problem: ApiProblem | null | undefined): string[] {
  const unmatched: string[] = [];
  const errors = problem?.errors;
  if (!errors) return unmatched;
  for (const [field, messages] of Object.entries(errors)) {
    const key = field.split('.').pop() ?? field;
    const controlName = Object.keys(form.controls).find((c) => c.toLowerCase() === key.toLowerCase());
    const control = controlName ? form.controls[controlName] : null;
    if (control) {
      control.setErrors({ ...(control.errors ?? {}), server: messages.join(' ') });
      control.markAsTouched();
    } else {
      unmatched.push(...messages);
    }
  }
  return unmatched;
}
