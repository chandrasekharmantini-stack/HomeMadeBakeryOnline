using Bakery.Domain.Enums;

namespace Bakery.Application.Dtos;

// ---------- Auth ----------
public sealed record RegisterRequest(string FullName, string Email, string MobileNumber, string Password, string ConfirmPassword, bool ProductUpdatesOptIn = false);

public sealed record LoginRequest(string Email, string Password);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword, string ConfirmPassword);

public sealed record ProfileDto(Guid Id, string FullName, string Email, string MobileNumber, IReadOnlyList<string> Roles, bool MustChangePassword, bool ProductUpdatesOptIn = false);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmPassword);

/// <summary>Customer opt-in for product update emails (new products, price and availability changes).</summary>
public sealed record UpdatePreferencesRequest(bool ProductUpdates);

public sealed record AuthResponse(string AccessToken, string TokenType, DateTime ExpiresAtUtc, ProfileDto User);

public sealed record MessageResponse(string Message);

public sealed record AdminEmailDto(string Email);

public sealed record UpdateAdminEmailRequest(string Email);

public sealed record CustomerEnquiryRequest(string FullName, string Email, string? Phone, string Message);

// ---------- Products ----------
public sealed record CategoryDto(int Id, string Name);

public sealed record ProductImageDto(int Id, string Url, bool IsPrimary);

public sealed record CustomisationOptionDto(int Id, string Name, int SortOrder, bool IsActive);

public sealed record CustomisationGroupDto(int Id, string Name, bool IsRequired, int SortOrder, IReadOnlyList<CustomisationOptionDto> Options);

public sealed record ProductDto(
    int Id,
    string Name,
    string? Description,
    int CategoryId,
    string CategoryName,
    decimal Price,
    int AvailableQuantity,
    string Unit,
    bool IsAvailable,
    bool InStock,
    bool AllowSpecialInstructions,
    IReadOnlyList<string> Ingredients,
    IReadOnlyList<ProductImageDto> Images,
    string? ProductImage,
    IReadOnlyList<CustomisationGroupDto> CustomisationGroups,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ProductListItemDto(
    int Id,
    string Name,
    string? Description,
    int CategoryId,
    string CategoryName,
    decimal Price,
    int AvailableQuantity,
    string Unit,
    bool IsAvailable,
    bool InStock,
    string? PrimaryImageUrl);

public sealed record SaveProductRequest(
    string Name,
    string? Description,
    int CategoryId,
    decimal Price,
    int AvailableQuantity,
    string Unit,
    bool IsAvailable,
    bool AllowSpecialInstructions,
    List<string>? Ingredients);

/// <summary>Exactly one of <see cref="AvailableQuantity"/> (absolute) or <see cref="AdjustBy"/> (delta) must be supplied.</summary>
public sealed record UpdateStockRequest(int? AvailableQuantity, int? AdjustBy, bool? IsAvailable);

public sealed record ReplaceIngredientsRequest(List<string> Ingredients);

public sealed record OptionInput(string Name, int SortOrder);

public sealed record CreateCustomisationGroupRequest(string Name, bool IsRequired, int SortOrder, List<OptionInput>? Options);

public sealed record UpdateCustomisationGroupRequest(string Name, bool IsRequired, int SortOrder);

public sealed record CreateCustomisationOptionRequest(string Name, int SortOrder);

public sealed record UpdateCustomisationOptionRequest(string Name, int SortOrder, bool IsActive);

// ---------- Cart ----------
public sealed record AddCartItemRequest(int ProductId, int Quantity, List<int>? OptionIds, string? SpecialInstructions);

public sealed record UpdateCartItemRequest(int Quantity);

public sealed record CustomisationSelection(string Group, string Option);

public sealed record CartItemDto(
    int Id,
    int ProductId,
    string ProductName,
    string? ImageUrl,
    string Unit,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    int AvailableQuantity,
    IReadOnlyList<int> OptionIds,
    IReadOnlyList<CustomisationSelection> Customisations,
    string? SpecialInstructions,
    bool IsValid,
    IReadOnlyList<string> Issues);

public sealed record CartDto(
    IReadOnlyList<CartItemDto> Items,
    int ItemCount,
    decimal SubTotal,
    decimal DeliveryCharge,
    decimal TotalAmount,
    bool HasIssues);

// ---------- Addresses ----------
public sealed record SaveAddressRequest(
    string AddressLine1,
    string? AddressLine2,
    string City,
    string State,
    string Pincode,
    string? Landmark,
    AddressType AddressType,
    bool IsDefault);

public sealed record AddressDto(
    int Id,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string State,
    string Pincode,
    string? Landmark,
    AddressType AddressType,
    bool IsDefault);

// ---------- Orders ----------
public sealed record PlaceOrderRequest(int AddressId, PaymentMethod PaymentMethod = PaymentMethod.CashOnDelivery);

public sealed record UpdateOrderStatusRequest(OrderStatus Status, string? Remarks = null);

/// <summary>
/// One line of the order after an admin edit. Provide <see cref="ItemId"/> to keep/update an existing line, or
/// <see cref="ProductId"/> to add a new product line. Existing lines that are not listed are removed.
/// </summary>
public sealed record UpdateOrderItemRequest(
    int? ItemId, int? ProductId, int Quantity, string? SpecialInstructions, List<int>? OptionIds);

/// <summary>Only the supplied parts change. The total is always recalculated by the server.</summary>
public sealed record UpdateOrderRequest(
    List<UpdateOrderItemRequest>? Items,
    SaveAddressRequest? DeliveryAddress,
    decimal? DeliveryCharge,
    string? Reason);

public sealed record SubmitOrderRequestRequest(string Reason, string? RequestedChanges);

/// <summary>Decision must be Approved or Rejected.</summary>
public sealed record DecideOrderRequestRequest(OrderRequestStatus Decision, string? Remarks);

public sealed record OrderRequestDto(
    int Id,
    int OrderId,
    string OrderNumber,
    OrderRequestType Type,
    OrderRequestStatus Status,
    string Reason,
    string? RequestedChanges,
    DateTime CreatedAt,
    DateTime? DecidedAt,
    string? AdminRemarks);

public sealed record OrderStatusHistoryDto(
    OrderStatus? PreviousStatus, OrderStatus NewStatus, string ChangedBy, string? Remarks, DateTime ChangedAt);

public sealed record EmailNotificationDto(
    Guid Id,
    int? OrderId,
    string RecipientEmail,
    EmailRecipientType RecipientType,
    EmailNotificationType NotificationType,
    string Subject,
    EmailStatus Status,
    int AttemptCount,
    DateTime CreatedAt,
    DateTime? SentAt,
    string? ErrorMessage);

public sealed record OrderItemDto(
    int Id,
    int ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    string Ingredients,
    IReadOnlyList<CustomisationSelection> Customisations,
    string? SpecialInstructions);

public sealed record OrderCustomerDto(Guid CustomerId, string Name, string Email, string MobileNumber);

public sealed record OrderDto(
    int Id,
    string OrderNumber,
    DateTime OrderDate,
    OrderStatus OrderStatus,
    PaymentMethod PaymentMethod,
    PaymentStatus PaymentStatus,
    OrderCustomerDto Customer,
    Bakery.Domain.Entities.AddressSnapshot? DeliveryAddress,
    decimal SubTotal,
    decimal DeliveryCharge,
    decimal TotalAmount,
    IReadOnlyList<OrderItemDto> Items,
    IReadOnlyList<OrderStatus> AllowedNextStatuses);

public sealed record OrderSummaryDto(
    int Id,
    string OrderNumber,
    DateTime OrderDate,
    OrderStatus OrderStatus,
    PaymentStatus PaymentStatus,
    string CustomerName,
    int ItemCount,
    decimal TotalAmount);

// ---------- Dashboard ----------
public sealed record DashboardDto(
    int TotalProducts,
    int AvailableProducts,
    int OutOfStockProducts,
    int TotalOrders,
    int PendingOrders,
    int ConfirmedOrders,
    int DeliveredOrders,
    IReadOnlyList<OrderSummaryDto> RecentOrders);
