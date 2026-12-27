import { shortPreview } from './product-card.component';

describe('shortPreview', () => {
  it('returns short text unchanged and an empty string for missing descriptions', () => {
    expect(shortPreview('Crisp and buttery.')).toBe('Crisp and buttery.');
    expect(shortPreview(null)).toBe('');
    expect(shortPreview(undefined)).toBe('');
    expect(shortPreview('   ')).toBe('');
  });

  it('collapses whitespace and line breaks', () => {
    expect(shortPreview('Line one.\n\nLine   two.')).toBe('Line one. Line two.');
  });

  it('cuts long text at a word boundary with an ellipsis', () => {
    const result = shortPreview('word '.repeat(100), 50);
    expect(result.endsWith('…')).toBeTrue();
    expect(result.length).toBeLessThanOrEqual(51);
    expect(result).not.toMatch(/wor…$/);
  });
});
