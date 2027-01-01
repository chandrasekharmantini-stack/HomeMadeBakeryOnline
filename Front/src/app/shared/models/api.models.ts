/** Types mirror the backend contract in API/docs/API.md (camelCase JSON, string enums). */

export type Role = 'Admin' | 'Customer';

export type OrderStatus =
  | 'Pending'
  | 'Confirmed'
  | 'Preparing'
  | 'Ready'
  | 'OutForDelivery'
  | 'Delivered'
  | 'Cancelled';

export type PaymentMethod = 'CashOnDelivery';
export type PaymentStatus = 'Pending' | 'Paid' | 'Failed' | 'Refunded' | 'Cancelled';
export type AddressType = 'Home' | 'Work' | 'Other';

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface MessageResponse {
  message: string;
}

export interface CustomerEnquiryRequest {
  fullName: string;
  email: string;
  phone: string | null;
  message: string;
}

/** RFC 7807 problem details returned by the API. */
export interface ApiProblem {
  status?: number;
  title?: string;
  detail?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

// ---------- Auth ----------
export interface Profile {
  id: string;
  fullName: string;
  email: string;
  mobileNumber: string;
  roles: Role[];
  /** True for a freshly seeded admin: the API answers 403 on admin endpoints until the password is changed. */
  mustChangePassword?: boolean;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

export interface AuthResponse {
  accessToken: string;
  tokenType: string;
  expiresAtUtc: string;
  user: Profile;
}

export interface RegisterRequest {
  fullName: string;
  email: string;
  mobileNumber: string;
  password: string;
  confirmPassword: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface ResetPasswordRequest {
  email: string;
  token: string;
  newPassword: string;
  confirmPassword: string;
}

// ---------- Products ----------
export interface Category {
  id: number;
  name: string;
}

export interface ProductImage {
  id: number;
  url: string;
  isPrimary: boolean;
}

export interface CustomisationOption {
  id: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface CustomisationGroup {
  id: number;
  name: string;
  isRequired: boolean;
  sortOrder: number;
  options: CustomisationOption[];
}

export interface Product {
  id: number;
  name: string;
  /** Null when the admin has not entered one (older products). */
  description: string | null;
  categoryId: number;
  categoryName: string;
  price: number;
  availableQuantity: number;
  unit: string;
  isAvailable: boolean;
  inStock: boolean;
  allowSpecialInstructions: boolean;
  ingredients: string[];
  images: ProductImage[];
  /** Convenience URL of the primary image, when the API provides it. */
  productImage?: string | null;
  customisationGroups: CustomisationGroup[];
  createdAt: string;
  updatedAt: string;
}

export interface ProductListItem {
  id: number;
  name: string;
  description: string | null;
  categoryId: number;
  categoryName: string;
  price: number;
  availableQuantity: number;
  unit: string;
  isAvailable: boolean;
  inStock: boolean;
  primaryImageUrl: string | null;
}

export interface ProductQuery {
  categoryId?: number | null;
  search?: string | null;
  page?: number;
  pageSize?: number;
}

export const MAX_PRODUCT_DESCRIPTION = 20000;

export interface SaveProductRequest {
  name: string;
  /**
   * Sent on both POST and PUT. On PUT the API keeps the stored text when this is null/omitted and
   * clears it when it is an empty string, so the form always sends a string.
   */
  description: string;
  categoryId: number;
  price: number;
  availableQuantity: number;
  unit: string;
  isAvailable: boolean;
  allowSpecialInstructions: boolean;
  ingredients: string[] | null;
}

export interface UpdateStockRequest {
  availableQuantity?: number;
  adjustBy?: number;
  isAvailable?: boolean;
}

export interface OptionInput {
  name: string;
  sortOrder: number;
}

export interface CreateCustomisationGroupRequest {
  name: string;
  isRequired: boolean;
  sortOrder: number;
  options?: OptionInput[];
}

export interface UpdateCustomisationGroupRequest {
  name: string;
  isRequired: boolean;
  sortOrder: number;
}

export interface UpdateCustomisationOptionRequest {
  name: string;
  sortOrder: number;
  isActive: boolean;
}

// ---------- Cart ----------
export interface CustomisationSelection {
  group: string;
  option: string;
}

export interface CartItem {
  id: number;
  productId: number;
  productName: string;
  imageUrl: string | null;
  unit: string;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
  availableQuantity: number;
  optionIds: number[];
  customisations: CustomisationSelection[];
  specialInstructions: string | null;
  isValid: boolean;
  issues: string[];
}

export interface Cart {
  items: CartItem[];
  itemCount: number;
  subTotal: number;
  deliveryCharge: number;
  totalAmount: number;
  hasIssues: boolean;
}

export interface AddCartItemRequest {
  productId: number;
  quantity: number;
  optionIds?: number[];
  specialInstructions?: string | null;
}

// ---------- Addresses ----------
export interface Address {
  id: number;
  addressLine1: string;
  addressLine2: string | null;
  city: string;
  state: string;
  pincode: string;
  landmark: string | null;
  addressType: AddressType;
  isDefault: boolean;
}

export type SaveAddressRequest = Omit<Address, 'id'>;

// ---------- Orders ----------
export interface AddressSnapshot {
  addressLine1: string;
  addressLine2: string | null;
  city: string;
  state: string;
  pincode: string;
  landmark: string | null;
  addressType: string;
}

export interface OrderItem {
  productId: number;
  productName: string;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
  ingredients: string;
  customisations: CustomisationSelection[];
  specialInstructions: string | null;
}

export interface OrderCustomer {
  customerId: string;
  name: string;
  email: string;
  mobileNumber: string;
}

export interface Order {
  id: number;
  orderNumber: string;
  orderDate: string;
  orderStatus: OrderStatus;
  paymentMethod: PaymentMethod;
  paymentStatus: PaymentStatus;
  customer: OrderCustomer;
  deliveryAddress: AddressSnapshot | null;
  subTotal: number;
  deliveryCharge: number;
  totalAmount: number;
  items: OrderItem[];
  allowedNextStatuses: OrderStatus[];
}

export interface OrderSummary {
  id: number;
  orderNumber: string;
  orderDate: string;
  orderStatus: OrderStatus;
  paymentStatus: PaymentStatus;
  customerName: string;
  itemCount: number;
  totalAmount: number;
}

export interface AdminOrderQuery {
  status?: OrderStatus | '' | null;
  search?: string | null;
  page?: number;
  pageSize?: number;
}

export interface Dashboard {
  totalProducts: number;
  availableProducts: number;
  outOfStockProducts: number;
  totalOrders: number;
  pendingOrders: number;
  confirmedOrders: number;
  deliveredOrders: number;
  recentOrders: OrderSummary[];
}
