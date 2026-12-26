using FoodDelivery.Common;
using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;

namespace FoodDelivery.Service.Interfaces.IFinance;

/// <summary>
/// SRP + OCP: Bộ tính toán công thức chia doanh thu cho 1 đơn hàng hoàn thành (pure logic, không phụ thuộc DB).
/// </summary>
public interface IOrderSettlementCalculator
{
    OrderSettlementCalculation Calculate(Order order, PlatformWallet settings);
}

/// <summary>
/// OCP + Strategy Pattern: Chiến lược hạch toán ví đối tác (Quán &amp; Shipper) theo phương thức thanh toán
/// (Online trả trước vs Tiền mặt COD).
/// </summary>
public interface IOrderPartnerSettlementStrategy
{
    bool CanHandle(PaymentMethod paymentMethod);
    Task<PartnerSettlementOutcome> SettlePartnersAsync(
        Order order,
        OrderSettlementCalculation calculation,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// SRP + ISP: Chính sách kiểm soát hạn mức ví ký quỹ &amp; công nợ COD của Shipper.
/// </summary>
public interface IShipperCodPolicyService
{
    decimal EstimateCodDeduction(Order order, PlatformWallet settings);

    Task<Result> ValidateCanAcceptOrderAsync(
        Guid shipperUserId,
        Order order,
        OrderDetail orderDetail,
        CancellationToken cancellationToken = default);

    Task<Result<ShipperCodWalletStatusDto>> GetCodStatusAsync(
        Guid shipperUserId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// ISP + DIP: Abstraction gọn nhẹ chỉ dành cho OrderService / ShipperService gọi khi đơn hoàn thành.
/// </summary>
public interface IOrderSettlementService
{
    Task<Result<OrderSettlementDto?>> SettleOrderAsync(
        Guid orderId,
        Guid? actorUserId = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// ISP + DIP: Abstraction quản trị tài chính &amp; Quỹ nền tảng chung cho tất cả Admin.
/// </summary>
public interface IPlatformFinanceService
{
    Task<Result<PlatformFinanceSummaryDto>> GetSummaryAsync(CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<PlatformTransactionDto>>> GetTransactionsAsync(
        int page = 1,
        int pageSize = 20,
        PlatformTransactionType? type = null,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<OrderSettlementDto>>> GetSettlementsAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<Result<PlatformFinanceSummaryDto>> UpdateSettingsAsync(
        Guid adminUserId,
        UpdatePlatformFinanceSettingsRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PlatformTransactionDto>> WithdrawAsync(
        Guid adminUserId,
        PlatformWalletWithdrawRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BackfillSettlementsResponseDto>> BackfillCompletedOrdersAsync(
        Guid adminUserId,
        CancellationToken cancellationToken = default);

    Task<Result<List<ShipperCodDebtItemDto>>> GetShipperCodDebtsAsync(
        bool onlyDebtors = false,
        CancellationToken cancellationToken = default);

    Task<Result<ShipperCodDebtItemDto>> SettleShipperCodDebtAsync(
        Guid adminUserId,
        Guid shipperId,
        SettleShipperCodDebtRequest request,
        CancellationToken cancellationToken = default);
}
