import {
  Address,
  AuthResponse,
  Cart,
  CartItem,
  Order,
  OrderSummary,
  PagedResult,
  Product,
  ProductListItem,
} from '../shared/models/api.models';

export function paged<T>(items: T[], page = 1, pageSize = 20, totalCount = items.length): PagedResult<T> {
  return { items, page, pageSize, totalCount, totalPages: Math.max(1, Math.ceil(totalCount / pageSize)) };
}

export function listItem(overrides: Partial<ProductListItem> = {}): ProductListItem {
  return {
    id: 1,
    name: 'Butter Biscuits',
    categoryId: 1,
    categoryName: 'Butter Biscuits',
    price: 150,
    availableQuantity: 20,
    unit: 'pack',
    isAvailable: true,
    inStock: true,
    primaryImageUrl: '/uploads/butter.jpg',
    description: 'Crisp and buttery.',
    ...overrides,
  };
}

export function product(overrides: Partial<Product> = {}): Product {
  return {
    id: 1,
    name: 'Butter Biscuits',
    description: 'Crisp and buttery.',
    categoryId: 1,
    categoryName: 'Butter Biscuits',
    price: 150,
    availableQuantity: 20,
    unit: 'pack',
    isAvailable: true,
    inStock: true,
    allowSpecialInstructions: true,
    ingredients: ['Flour', 'Butter'],
    images: [{ id: 1, url: '/uploads/butter.jpg', isPrimary: true }],
    customisationGroups: [
      {
        id: 10,
        name: 'Sugar level',
        isRequired: true,
        sortOrder: 1,
        options: [
          { id: 100, name: 'Regular Sugar', sortOrder: 1, isActive: true },
          { id: 101, name: 'Less Sugar', sortOrder: 2, isActive: true },
          { id: 102, name: 'Sugar-Free', sortOrder: 3, isActive: false },
        ],
      },
    ],
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-02T00:00:00Z',
    ...overrides,
  };
}

export function cartItem(overrides: Partial<CartItem> = {}): CartItem {
  return {
    id: 5,
    productId: 1,
    productName: 'Butter Biscuits',
    imageUrl: '/uploads/butter.jpg',
    unit: 'pack',
    unitPrice: 150,
    quantity: 2,
    lineTotal: 300,
    availableQuantity: 20,
    optionIds: [100],
    customisations: [{ group: 'Sugar level', option: 'Regular Sugar' }],
    specialInstructions: 'Extra crisp',
    isValid: true,
    issues: [],
    ...overrides,
  };
}

export function cart(overrides: Partial<Cart> = {}): Cart {
  return {
    items: [cartItem()],
    itemCount: 2,
    subTotal: 300,
    deliveryCharge: 40,
    totalAmount: 340,
    hasIssues: false,
    ...overrides,
  };
}

export function address(overrides: Partial<Address> = {}): Address {
  return {
    id: 1,
    addressLine1: '12 MG Road',
    addressLine2: null,
    city: 'Bengaluru',
    state: 'Karnataka',
    pincode: '560001',
    landmark: 'Near park',
    addressType: 'Home',
    isDefault: true,
    ...overrides,
  };
}

export function order(overrides: Partial<Order> = {}): Order {
  return {
    id: 7,
    orderNumber: 'HMB-20260101-ABC123',
    orderDate: '2026-01-01T10:00:00Z',
    orderStatus: 'Pending',
    paymentMethod: 'CashOnDelivery',
    paymentStatus: 'Pending',
    customer: { customerId: 'c1', name: 'Asha Rao', email: 'asha@example.com', mobileNumber: '9876543210' },
    deliveryAddress: {
      addressLine1: '12 MG Road',
      addressLine2: null,
      city: 'Bengaluru',
      state: 'Karnataka',
      pincode: '560001',
      landmark: null,
      addressType: 'Home',
    },
    subTotal: 300,
    deliveryCharge: 40,
    totalAmount: 340,
    items: [
      {
        productId: 1,
        productName: 'Butter Biscuits',
        unitPrice: 150,
        quantity: 2,
        lineTotal: 300,
        ingredients: 'Flour, Butter',
        customisations: [{ group: 'Sugar level', option: 'Less Sugar' }],
        specialInstructions: 'Extra crisp',
      },
    ],
    allowedNextStatuses: ['Confirmed', 'Cancelled'],
    ...overrides,
  };
}

export function orderSummary(overrides: Partial<OrderSummary> = {}): OrderSummary {
  return {
    id: 7,
    orderNumber: 'HMB-20260101-ABC123',
    orderDate: '2026-01-01T10:00:00Z',
    orderStatus: 'Pending',
    paymentStatus: 'Pending',
    customerName: 'Asha Rao',
    itemCount: 2,
    totalAmount: 340,
    ...overrides,
  };
}

/** An auth response whose token expires `minutes` from now. */
export function authResponse(roles: ('Admin' | 'Customer')[] = ['Customer'], minutes = 60): AuthResponse {
  return {
    accessToken: 'test-token',
    tokenType: 'Bearer',
    expiresAtUtc: new Date(Date.now() + minutes * 60_000).toISOString(),
    user: { id: 'u1', fullName: 'Asha Rao', email: 'asha@example.com', mobileNumber: '9876543210', roles },
  };
}
