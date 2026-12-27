import { ComponentFixture } from '@angular/core/testing';

/** Types into an input/textarea found by CSS selector and notifies Angular forms. */
export function setValue<T>(fixture: ComponentFixture<T>, selector: string, value: string): void {
  const el = fixture.nativeElement.querySelector(selector) as HTMLInputElement | HTMLTextAreaElement | null;
  if (!el) throw new Error(`No element for selector: ${selector}`);
  el.value = value;
  el.dispatchEvent(new Event('input'));
  el.dispatchEvent(new Event('blur'));
}

export function click<T>(fixture: ComponentFixture<T>, selector: string, index = 0): void {
  const els = fixture.nativeElement.querySelectorAll(selector) as NodeListOf<HTMLElement>;
  const el = els[index];
  if (!el) throw new Error(`No element #${index} for selector: ${selector}`);
  el.click();
}

export function submit<T>(fixture: ComponentFixture<T>, selector = 'form'): void {
  const form = fixture.nativeElement.querySelector(selector) as HTMLFormElement;
  form.dispatchEvent(new Event('submit'));
}

export function text<T>(fixture: ComponentFixture<T>): string {
  return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
}

export function all<T>(fixture: ComponentFixture<T>, selector: string): HTMLElement[] {
  return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll<HTMLElement>(selector));
}

export async function settle<T>(fixture: ComponentFixture<T>): Promise<void> {
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
}
