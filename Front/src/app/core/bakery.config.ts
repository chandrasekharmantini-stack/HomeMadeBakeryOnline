/** Static bakery branding and contact details. Replace with the real business details before go-live. */
export const BAKERY = {
  name: 'Homemade Bakery',
  tagline: 'Small-batch biscuits & cakes, baked fresh at home',
  phone: '+91 90000 00000',
  email: 'hello@homemadebakery.example',
  address: 'Home kitchen, India',
  hours: 'Mon – Sat, 9:00 AM – 7:00 PM',
} as const;

/** Mirrors backend image upload limits (ImageUpload options defaults). */
export const IMAGE_UPLOAD = {
  maxBytes: 2 * 1024 * 1024,
  maxImages: 5,
  allowedTypes: ['image/jpeg', 'image/png', 'image/webp'],
} as const;

export const MAX_QUANTITY_PER_LINE = 50;
export const MAX_SPECIAL_INSTRUCTIONS = 500;
