import { Pipe, PipeTransform } from '@angular/core';
import { environment } from '../../../environments/environment';

export const PLACEHOLDER_IMAGE = 'placeholder-product.svg';

/** Product images come back as `/uploads/<name>`; prefix them with the API origin. */
export function resolveImageUrl(url: string | null | undefined): string {
  if (!url) return PLACEHOLDER_IMAGE;
  if (/^(https?:|blob:|data:)/i.test(url)) return url;
  return `${environment.apiBaseUrl}${url.startsWith('/') ? '' : '/'}${url}`;
}

@Pipe({ name: 'imageUrl' })
export class ImageUrlPipe implements PipeTransform {
  transform(url: string | null | undefined): string {
    return resolveImageUrl(url);
  }
}
